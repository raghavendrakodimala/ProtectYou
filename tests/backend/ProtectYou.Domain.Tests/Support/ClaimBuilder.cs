using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Support;

/// <summary>
/// Arranges a <see cref="Claim"/> for Domain tests (T2.02a; LLD-2.2 r7.5 note "Domain test support") through
/// <see cref="PrivateAccess"/>. Defaults: a valid, unassigned <see cref="ClaimStatus.Lodged"/> claim at version 1,
/// under the given terms (or <see cref="PolicyTermsBuilder"/> defaults), so the claim's policy, market, line and
/// currency are the terms' (claim currency = market currency). Builders arrange state only: once a real method
/// exists, a test of that behaviour drives it, not the builder. Later G2 tasks may add methods here but never change
/// what an existing one produces.
/// </summary>
internal sealed class ClaimBuilder
{
    /// <summary>Name of the private backing list of <see cref="Claim.ReserveMovements"/>.</summary>
    public const string ReserveMovementsField = "reserveMovements";

    /// <summary>Name of the private backing list of <see cref="Claim.Payments"/>.</summary>
    public const string PaymentsField = "payments";

    /// <summary>Default claim number (matches <c>ck_claims_number</c>).</summary>
    public const string DefaultNumber = "UK-MOT-000001";

    /// <summary>Default time the claim was reported.</summary>
    public static readonly DateTimeOffset DefaultReportedAt = new(2026, 1, 10, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Default date of loss (before the report date, <c>ck_claims_loss_date</c>).</summary>
    public static readonly DateOnly DefaultDateOfLoss = new(2026, 1, 8);

    /// <summary>Staff member recorded on arranged movements and payments when the claim has no assignee.</summary>
    public static readonly Guid DefaultActorId = Guid.Parse("0197a000-0000-7000-8000-000000000001");

    /// <summary>Time between arranged steps: reserve movements first, then payments, each in arrangement order.</summary>
    public static readonly TimeSpan StepDelay = TimeSpan.FromMinutes(10);

    private readonly List<(CostType CostType, decimal Total)> reserves = [];
    private readonly List<PaymentBuilder> paymentBuilders = [];
    private readonly PolicyTerms terms;
    private string number = DefaultNumber;
    private ClaimStatus status = ClaimStatus.Lodged;
    private Guid? assigneeId;
    private int reopenCount;
    private DateOnly? followUpDate;
    private DateOnly dateOfLoss = DefaultDateOfLoss;
    private int version = 1;

    /// <summary>Starts a claim under the default <see cref="PolicyTermsBuilder"/> terms.</summary>
    public ClaimBuilder()
        : this(new PolicyTermsBuilder().Build())
    {
    }

    /// <summary>Starts a claim under the given terms.</summary>
    /// <param name="terms">The policy terms; the claim takes their policy id, market, line and currency.</param>
    public ClaimBuilder(PolicyTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        this.terms = terms;
    }

    /// <summary>The terms the claim is built under (pass these to the claim methods under test).</summary>
    public PolicyTerms Terms => terms;

    /// <summary>Sets the claim number (normalized).</summary>
    /// <param name="value">The claim number.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithNumber(string value)
    {
        number = value;
        return this;
    }

    /// <summary>Sets the status.</summary>
    /// <param name="value">The status.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithStatus(ClaimStatus value)
    {
        status = value;
        return this;
    }

    /// <summary>Sets the assignee.</summary>
    /// <param name="value">The assignee's user id, or null.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithAssignee(Guid? value)
    {
        assigneeId = value;
        return this;
    }

    /// <summary>Sets the reopen count.</summary>
    /// <param name="value">The reopen count.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithReopenCount(int value)
    {
        reopenCount = value;
        return this;
    }

    /// <summary>Sets the follow-up date (T2.04).</summary>
    /// <param name="value">The follow-up date, or null.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithFollowUpDate(DateOnly? value)
    {
        followUpDate = value;
        return this;
    }

    /// <summary>Sets the date of loss.</summary>
    /// <param name="value">The date of loss.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithDateOfLoss(DateOnly value)
    {
        dateOfLoss = value;
        return this;
    }

    /// <summary>Sets the version.</summary>
    /// <param name="value">The version.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithVersion(int value)
    {
        version = value;
        return this;
    }

    /// <summary>
    /// Appends a reserve movement that brings the reserve of <paramref name="costType"/> to <paramref name="total"/>:
    /// <c>Delta</c> = total − current reserve, <c>ResultingTotal</c> = total; the first movement of a cost type is
    /// <see cref="ReserveMovementKind.Initial"/>, later ones <see cref="ReserveMovementKind.Adjustment"/>.
    /// </summary>
    /// <param name="costType">The cost type.</param>
    /// <param name="total">The new reserve total, in the claim currency.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithReserve(CostType costType, decimal total)
    {
        reserves.Add((costType, total));
        return this;
    }

    /// <summary>
    /// Appends a payment numbered count + 1, arranged by a <see cref="PaymentBuilder"/> (cost type, payee, gross,
    /// excess applied, status); net = gross − excess applied.
    /// </summary>
    /// <param name="configure">Arranges the payment; null keeps the <see cref="PaymentBuilder"/> defaults.</param>
    /// <returns>This builder.</returns>
    public ClaimBuilder WithPayment(Action<PaymentBuilder>? configure = null)
    {
        var builder = new PaymentBuilder();
        configure?.Invoke(builder);
        paymentBuilders.Add(builder);
        return this;
    }

    /// <summary>Builds the claim.</summary>
    /// <returns>The claim.</returns>
    public Claim Build()
    {
        var claimant = PrivateAccess.Create<Claimant>();
        PrivateAccess.Set(claimant, nameof(Claimant.Id), Guid.CreateVersion7());
        PrivateAccess.Set(claimant, nameof(Claimant.Name), "Test Claimant");
        PrivateAccess.Set(claimant, nameof(Claimant.Phone), "+440000000000");
        PrivateAccess.Set(claimant, nameof(Claimant.Email), "claimant@example.test");
        PrivateAccess.Set(claimant, nameof(Claimant.Address), "1 Test Street");

        var loss = PrivateAccess.Create<LossEvent>();
        PrivateAccess.Set(loss, nameof(LossEvent.Description), "Test loss");
        PrivateAccess.Set(loss, nameof(LossEvent.DateOfLoss), dateOfLoss);
        PrivateAccess.Set(loss, nameof(LossEvent.Location), "Test location");

        var claim = PrivateAccess.Create<Claim>();
        PrivateAccess.Set(claim, nameof(Claim.Id), Guid.CreateVersion7());
        PrivateAccess.Set(claim, nameof(Claim.Number), ClaimNumber.Normalize(number));
        PrivateAccess.Set(claim, nameof(Claim.PolicyId), terms.PolicyId);
        PrivateAccess.Set(claim, nameof(Claim.Market), terms.Market);
        PrivateAccess.Set(claim, nameof(Claim.Line), terms.Line);
        PrivateAccess.Set(claim, nameof(Claim.Currency), terms.Currency);
        PrivateAccess.Set(claim, nameof(Claim.Status), status);
        PrivateAccess.Set(claim, nameof(Claim.AssigneeId), assigneeId);
        PrivateAccess.Set(claim, nameof(Claim.ReopenCount), reopenCount);
        PrivateAccess.Set(claim, nameof(Claim.FollowUpDate), followUpDate);
        PrivateAccess.Set(claim, nameof(Claim.ReportedAt), DefaultReportedAt);
        PrivateAccess.Set(claim, nameof(Claim.Loss), loss);
        PrivateAccess.Set(claim, nameof(Claim.Claimant), claimant);
        PrivateAccess.Set(claim, nameof(Claim.Version), version);

        var actorId = assigneeId ?? DefaultActorId;
        var at = DefaultReportedAt;

        foreach (var (costType, total) in reserves)
        {
            at += StepDelay;
            var previous = claim.ReserveMovements.LastOrDefault(m => m.CostType == costType);
            var current = previous?.ResultingTotal ?? Money.Zero(terms.Currency);
            var resulting = new Money(total, terms.Currency);

            var movement = PrivateAccess.Create<ReserveMovement>();
            PrivateAccess.Set(movement, nameof(ReserveMovement.Id), Guid.CreateVersion7());
            PrivateAccess.Set(movement, nameof(ReserveMovement.CostType), costType);
            PrivateAccess.Set(movement, nameof(ReserveMovement.Kind), previous is null ? ReserveMovementKind.Initial : ReserveMovementKind.Adjustment);
            PrivateAccess.Set(movement, nameof(ReserveMovement.Delta), resulting.Subtract(current));
            PrivateAccess.Set(movement, nameof(ReserveMovement.ResultingTotal), resulting);
            PrivateAccess.Set(movement, nameof(ReserveMovement.ActorId), actorId);
            PrivateAccess.Set(movement, nameof(ReserveMovement.OccurredAt), at);
            PrivateAccess.Set(movement, nameof(ReserveMovement.AuditEventId), Guid.CreateVersion7());
            PrivateAccess.Append(claim, ReserveMovementsField, movement);
        }

        foreach (var builder in paymentBuilders)
        {
            at += StepDelay;
            var payment = builder.Build(claim.Payments.Count + 1, terms.Currency, claimant.Id, actorId, at);
            PrivateAccess.Append(claim, PaymentsField, payment);
        }

        return claim;
    }
}
