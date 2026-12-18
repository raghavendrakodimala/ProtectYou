using System.Reflection;
using System.Runtime.CompilerServices;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using PolicyEntity = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Domain.Tests.Support;

/// <summary>
/// Self-tests of the Domain test builders (T2.02a; LLD-2.2 r7.5 note "Domain test support", LD-15): every member
/// they reach by reflection exists, a built claim exposes exactly the arranged values, and the Domain carries nothing
/// for tests (no <see cref="InternalsVisibleToAttribute"/>). Run after every merge that touches <c>Support/</c>.
/// </summary>
public sealed class SupportSelfTests
{
    private static readonly Guid Adjuster = Guid.Parse("0197a000-0000-7000-8000-0000000000c1");

    /// <summary>Every private setter the builders use, by declaring type and property name.</summary>
    public static TheoryData<Type, string> ReflectedProperties()
    {
        var data = new TheoryData<Type, string>();
        foreach (var name in new[]
        {
            nameof(Claim.Id), nameof(Claim.Number), nameof(Claim.PolicyId), nameof(Claim.Market), nameof(Claim.Line),
            nameof(Claim.Currency), nameof(Claim.Status), nameof(Claim.AssigneeId), nameof(Claim.FollowUpDate), nameof(Claim.ReopenCount),
            nameof(Claim.ReportedAt), nameof(Claim.Loss), nameof(Claim.Claimant), nameof(Claim.Version),
        })
        {
            data.Add(typeof(Claim), name);
        }

        foreach (var name in new[] { nameof(Claimant.Id), nameof(Claimant.Name), nameof(Claimant.Phone), nameof(Claimant.Email), nameof(Claimant.Address) })
        {
            data.Add(typeof(Claimant), name);
        }

        foreach (var name in new[] { nameof(LossEvent.Description), nameof(LossEvent.DateOfLoss), nameof(LossEvent.Location) })
        {
            data.Add(typeof(LossEvent), name);
        }

        foreach (var name in new[]
        {
            nameof(ReserveMovement.Id), nameof(ReserveMovement.CostType), nameof(ReserveMovement.Kind), nameof(ReserveMovement.Delta),
            nameof(ReserveMovement.ResultingTotal), nameof(ReserveMovement.ActorId), nameof(ReserveMovement.OccurredAt),
            nameof(ReserveMovement.AuditEventId),
        })
        {
            data.Add(typeof(ReserveMovement), name);
        }

        foreach (var name in new[]
        {
            nameof(Payment.Id), nameof(Payment.Number), nameof(Payment.CostType), nameof(Payment.PayeeType), nameof(Payment.PayeeId),
            nameof(Payment.Gross), nameof(Payment.ExcessApplied), nameof(Payment.Net), nameof(Payment.Status),
            nameof(Payment.RequestedAt), nameof(Payment.RequestedBy), nameof(Payment.ConfirmedAt), nameof(Payment.Reference),
        })
        {
            data.Add(typeof(Payment), name);
        }

        foreach (var name in new[]
        {
            nameof(PaymentStateChange.Id), nameof(PaymentStateChange.From), nameof(PaymentStateChange.To), nameof(PaymentStateChange.ActorId),
            nameof(PaymentStateChange.OccurredAt), nameof(PaymentStateChange.Reference), nameof(PaymentStateChange.AuditEventId),
        })
        {
            data.Add(typeof(PaymentStateChange), name);
        }

        foreach (var name in new[]
        {
            nameof(PolicyEntity.Id), nameof(PolicyEntity.PolicyNumber), nameof(PolicyEntity.Line), nameof(PolicyEntity.Market),
            nameof(PolicyEntity.Currency), nameof(PolicyEntity.InceptionDate), nameof(PolicyEntity.ExpiryDate),
            nameof(PolicyEntity.CancellationDate), nameof(PolicyEntity.Excess), nameof(PolicyEntity.SumInsured),
        })
        {
            data.Add(typeof(PolicyEntity), name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ReflectedProperties))]
    public void Every_reflected_property_has_a_setter(Type type, string property)
    {
        Assert.NotNull(PrivateAccess.Setter(type, property));
    }

    [Theory]
    [InlineData(typeof(Claim), ClaimBuilder.ReserveMovementsField, typeof(ReserveMovement))]
    [InlineData(typeof(Claim), ClaimBuilder.PaymentsField, typeof(Payment))]
    [InlineData(typeof(Payment), PaymentBuilder.HistoryField, typeof(PaymentStateChange))]
    public void Every_reflected_backing_list_exists(Type type, string field, Type itemType)
    {
        Assert.NotNull(PrivateAccess.BackingList(type, field, itemType));
    }

    [Theory]
    [InlineData(typeof(Claim))]
    [InlineData(typeof(Claimant))]
    [InlineData(typeof(LossEvent))]
    [InlineData(typeof(ReserveMovement))]
    [InlineData(typeof(Payment))]
    [InlineData(typeof(PaymentStateChange))]
    [InlineData(typeof(PolicyEntity))]
    public void Every_built_type_has_a_private_parameterless_constructor(Type type)
    {
        var constructor = type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes);

        Assert.NotNull(constructor);
        Assert.True(constructor.IsPrivate);
    }

    [Fact]
    public void Create_runs_field_initializers()
    {
        var claim = PrivateAccess.Create<Claim>();

        Assert.NotNull(claim.ReserveMovements);
        Assert.Empty(claim.ReserveMovements);
        Assert.NotNull(claim.Payments);
        Assert.Empty(claim.Payments);
    }

    [Fact]
    public void A_missing_property_throws_naming_the_type_and_member()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PrivateAccess.Setter(typeof(Claim), "NoSuchProperty"));

        Assert.Contains(typeof(Claim).FullName!, ex.Message, StringComparison.Ordinal);
        Assert.Contains("NoSuchProperty", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_backing_list_throws_naming_the_type_and_member()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PrivateAccess.BackingList(typeof(Claim), "noSuchList", typeof(Payment)));

        Assert.Contains(typeof(Claim).FullName!, ex.Message, StringComparison.Ordinal);
        Assert.Contains("noSuchList", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_backing_list_of_another_item_type_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => PrivateAccess.BackingList(typeof(Claim), ClaimBuilder.PaymentsField, typeof(ReserveMovement)));
    }

    [Fact]
    public void The_Domain_grants_no_internals_to_tests()
    {
        var domain = typeof(Claim).Assembly;

        Assert.Empty(domain.GetCustomAttributes<InternalsVisibleToAttribute>());
    }

    [Fact]
    public void Default_terms_are_the_documented_defaults()
    {
        var terms = new PolicyTermsBuilder().Build();

        Assert.Equal(LineOfBusiness.Motor, terms.Line);
        Assert.Equal(new MarketCode(PolicyTermsBuilder.DefaultMarket), terms.Market);
        Assert.Equal(new Currency(PolicyTermsBuilder.DefaultCurrency), terms.Currency);
        Assert.Equal(PolicyTermsBuilder.DefaultInception, terms.InceptionDate);
        Assert.Equal(PolicyTermsBuilder.DefaultExpiry, terms.ExpiryDate);
        Assert.Null(terms.CancellationDate);
        Assert.Equal(new Money(PolicyTermsBuilder.DefaultExcess, terms.Currency), terms.Excess);
    }

    [Fact]
    public void Terms_builder_applies_every_arranged_value()
    {
        var id = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");
        var terms = new PolicyTermsBuilder()
            .WithPolicyId(id)
            .WithLine(LineOfBusiness.Property)
            .WithMarket("IN", "INR")
            .WithCover(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))
            .WithCancellation(new DateOnly(2026, 3, 1))
            .WithExcess(10000m)
            .Build();

        Assert.Equal(id, terms.PolicyId);
        Assert.Equal(LineOfBusiness.Property, terms.Line);
        Assert.Equal(new MarketCode("IN"), terms.Market);
        Assert.Equal(new Currency("INR"), terms.Currency);
        Assert.Equal(new DateOnly(2026, 1, 1), terms.InceptionDate);
        Assert.Equal(new DateOnly(2026, 12, 31), terms.ExpiryDate);
        Assert.Equal(new DateOnly(2026, 3, 1), terms.CancellationDate);
        Assert.Equal(new Money(10000m, new Currency("INR")), terms.Excess);
    }

    [Fact]
    public void Default_claim_is_a_valid_unassigned_lodged_claim_under_the_terms()
    {
        var builder = new ClaimBuilder();
        var claim = builder.Build();
        var terms = builder.Terms;

        Assert.NotEqual(Guid.Empty, claim.Id);
        Assert.Equal(ClaimNumber.Normalize(ClaimBuilder.DefaultNumber), claim.Number);
        Assert.Equal(terms.PolicyId, claim.PolicyId);
        Assert.Equal(terms.Market, claim.Market);
        Assert.Equal(terms.Line, claim.Line);
        Assert.Equal(terms.Currency, claim.Currency);
        Assert.Equal(ClaimStatus.Lodged, claim.Status);
        Assert.Null(claim.AssigneeId);
        Assert.Null(claim.Closure);
        Assert.Null(claim.FollowUpDate);
        Assert.Equal(0, claim.ReopenCount);
        Assert.Equal(ClaimBuilder.DefaultReportedAt, claim.ReportedAt);
        Assert.Equal(ClaimBuilder.DefaultDateOfLoss, claim.Loss.DateOfLoss);
        Assert.True(claim.Loss.DateOfLoss <= DateOnly.FromDateTime(claim.ReportedAt.UtcDateTime));
        Assert.NotNull(claim.Claimant);
        Assert.NotEqual(Guid.Empty, claim.Claimant.Id);
        Assert.Equal(1, claim.Version);
        Assert.Empty(claim.ReserveMovements);
        Assert.Empty(claim.Payments);
    }

    [Fact]
    public void Claim_currency_follows_the_terms_market()
    {
        var terms = new PolicyTermsBuilder().WithMarket("IN", "INR").Build();

        var claim = new ClaimBuilder(terms).WithNumber("in-mot-000002").Build();

        Assert.Equal(new MarketCode("IN"), claim.Market);
        Assert.Equal(new Currency("INR"), claim.Currency);
        Assert.Equal("IN-MOT-000002", claim.Number.Value);
    }

    [Fact]
    public void Built_claim_exposes_exactly_the_arranged_values()
    {
        var claim = new ClaimBuilder()
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Adjuster)
            .WithReopenCount(2)
            .WithDateOfLoss(new DateOnly(2026, 1, 2))
            .WithVersion(7)
            .Build();

        Assert.Equal(ClaimStatus.Approved, claim.Status);
        Assert.Equal(Adjuster, claim.AssigneeId);
        Assert.Equal(2, claim.ReopenCount);
        Assert.Equal(new DateOnly(2026, 1, 2), claim.Loss.DateOfLoss);
        Assert.Equal(7, claim.Version);
        Assert.Empty(claim.ReserveMovements);
        Assert.Empty(claim.Payments);
    }

    [Fact]
    public void WithReserve_appends_Initial_then_Adjustment_per_cost_type()
    {
        var claim = new ClaimBuilder()
            .WithAssignee(Adjuster)
            .WithReserve(CostType.Indemnity, 1000m)
            .WithReserve(CostType.Expense, 200m)
            .WithReserve(CostType.Indemnity, 1500m)
            .WithReserve(CostType.Indemnity, 400m)
            .Build();
        var gbp = claim.Currency;

        Assert.Collection(
            claim.ReserveMovements,
            m => AssertMovement(m, CostType.Indemnity, ReserveMovementKind.Initial, 1000m, 1000m),
            m => AssertMovement(m, CostType.Expense, ReserveMovementKind.Initial, 200m, 200m),
            m => AssertMovement(m, CostType.Indemnity, ReserveMovementKind.Adjustment, 500m, 1500m),
            m => AssertMovement(m, CostType.Indemnity, ReserveMovementKind.Adjustment, -1100m, 400m));
        Assert.All(claim.ReserveMovements, m =>
        {
            Assert.Equal(gbp, m.Delta.Currency);
            Assert.Equal(gbp, m.ResultingTotal.Currency);
            Assert.Equal(Adjuster, m.ActorId);
            Assert.Null(m.Reason);
            Assert.NotEqual(Guid.Empty, m.Id);
        });
        Assert.Equal(claim.ReserveMovements.Select(m => m.OccurredAt).Order(), claim.ReserveMovements.Select(m => m.OccurredAt));
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Default_payment_is_a_requested_indemnity_payment_to_the_claimant()
    {
        var claim = new ClaimBuilder().WithPayment().Build();

        var payment = Assert.Single(claim.Payments);
        Assert.Equal(1, payment.Number);
        Assert.Equal(CostType.Indemnity, payment.CostType);
        Assert.Equal(PayeeType.Claimant, payment.PayeeType);
        Assert.Equal(claim.Claimant.Id, payment.PayeeId);
        Assert.Equal(new Money(PaymentBuilder.DefaultGross, claim.Currency), payment.Gross);
        Assert.Equal(Money.Zero(claim.Currency), payment.ExcessApplied);
        Assert.Equal(new Money(PaymentBuilder.DefaultGross, claim.Currency), payment.Net);
        Assert.Equal(PaymentStatus.Requested, payment.Status);
        Assert.Equal(ClaimBuilder.DefaultActorId, payment.RequestedBy);
        Assert.Null(payment.ConfirmedAt);
        Assert.Null(payment.Reference);
        Assert.Null(payment.ExpenseLabel);
        Assert.Null(payment.RetryOfPaymentId);
        var change = Assert.Single(payment.History);
        Assert.Null(change.From);
        Assert.Equal(PaymentStatus.Requested, change.To);
        Assert.Equal(payment.RequestedAt, change.OccurredAt);
    }

    [Fact]
    public void WithPayment_applies_every_arranged_value_and_numbers_payments_in_order()
    {
        var repairer = Guid.Parse("0197a000-0000-7000-8000-0000000000e1");
        var vendor = Guid.Parse("0197a000-0000-7000-8000-0000000000e2");

        var claim = new ClaimBuilder()
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Adjuster)
            .WithPayment(p => p.WithPayee(PayeeType.Repairer, repairer).WithGross(1200m).WithExcessApplied(250m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithPayee(PayeeType.Vendor, vendor).WithGross(80m).WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithStatus(PaymentStatus.Cancelled))
            .Build();
        var gbp = claim.Currency;

        Assert.Equal([1, 2, 3], claim.Payments.Select(p => p.Number));

        var confirmed = claim.Payments[0];
        Assert.Equal(CostType.Indemnity, confirmed.CostType);
        Assert.Equal(PayeeType.Repairer, confirmed.PayeeType);
        Assert.Equal(repairer, confirmed.PayeeId);
        Assert.Equal(new Money(1200m, gbp), confirmed.Gross);
        Assert.Equal(new Money(250m, gbp), confirmed.ExcessApplied);
        Assert.Equal(new Money(950m, gbp), confirmed.Net);
        Assert.Equal(PaymentStatus.Confirmed, confirmed.Status);
        Assert.Equal(Adjuster, confirmed.RequestedBy);
        Assert.Equal(PaymentBuilder.Reference(1), confirmed.Reference);
        Assert.Equal(confirmed.RequestedAt + PaymentBuilder.StatusChangeDelay, confirmed.ConfirmedAt);
        AssertHistory(confirmed, PaymentStatus.Confirmed);
        Assert.Equal(PaymentBuilder.Reference(1), confirmed.History[1].Reference);

        var failed = claim.Payments[1];
        Assert.Equal(CostType.Expense, failed.CostType);
        Assert.Equal(PayeeType.Vendor, failed.PayeeType);
        Assert.Equal(vendor, failed.PayeeId);
        Assert.Equal(new Money(80m, gbp), failed.Gross);
        Assert.Equal(Money.Zero(gbp), failed.ExcessApplied);
        Assert.Equal(new Money(80m, gbp), failed.Net);
        Assert.Equal(PaymentStatus.Failed, failed.Status);
        Assert.Null(failed.Reference);
        Assert.Null(failed.ConfirmedAt);
        AssertHistory(failed, PaymentStatus.Failed);

        var cancelled = claim.Payments[2];
        Assert.Equal(PaymentStatus.Cancelled, cancelled.Status);
        Assert.Equal(claim.Claimant.Id, cancelled.PayeeId);
        AssertHistory(cancelled, PaymentStatus.Cancelled);

        Assert.All(claim.Payments, p => Assert.Equal(p.Gross, p.ExcessApplied.Add(p.Net)));
        Assert.Equal(9, claim.Payments.Select(p => p.Id).Concat(claim.Payments.SelectMany(p => p.History).Select(h => h.Id)).Distinct().Count());
    }

    [Fact]
    public void Command_context_builder_has_fixed_defaults_and_applies_every_arranged_value()
    {
        var defaults = new CommandContextBuilder().Build();

        Assert.Equal(CommandContextBuilder.DefaultNow, defaults.Now);
        Assert.Equal(TimeSpan.Zero, defaults.Now.Offset);
        Assert.Equal(DateOnly.FromDateTime(CommandContextBuilder.DefaultNow.UtcDateTime), defaults.Today);
        Assert.Null(defaults.Assignee);
        Assert.Equal(2, defaults.Defaults.Currencies.MinorUnits(new Currency(PolicyTermsBuilder.DefaultCurrency)));
        Assert.True(defaults.Defaults.Markets.ContainsKey(new MarketCode(PolicyTermsBuilder.DefaultMarket)));
        Assert.Equal(10, defaults.Defaults.Reason.Min);
        Assert.Equal(1000, defaults.Defaults.Reason.Max);

        var at = new DateTimeOffset(2027, 3, 4, 23, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2027, 3, 4), new CommandContextBuilder().At(at).Build().Today);

        var assignee = new Actor(Adjuster, "Ada Adjuster", Role.Adjuster);
        var snapshot = CommandContextBuilder.DefaultSnapshot();
        var arranged = new CommandContextBuilder()
            .At(at)
            .OnBusinessDay(new DateOnly(2027, 3, 5))
            .WithDefaults(snapshot)
            .WithAssignee(assignee)
            .Build();

        Assert.Equal(at, arranged.Now);
        Assert.Equal(new DateOnly(2027, 3, 5), arranged.Today);
        Assert.Same(snapshot, arranged.Defaults);
        Assert.Same(assignee, arranged.Assignee);
    }

    [Fact]
    public void WithFollowUpDate_sets_the_follow_up_date()
    {
        Assert.Null(new ClaimBuilder().Build().FollowUpDate);
        Assert.Equal(new DateOnly(2026, 3, 1), new ClaimBuilder().WithFollowUpDate(new DateOnly(2026, 3, 1)).Build().FollowUpDate);
    }

    [Fact]
    public void Builders_never_share_state_between_built_claims()
    {
        var builder = new ClaimBuilder().WithReserve(CostType.Indemnity, 100m).WithPayment();

        var first = builder.Build();
        var second = builder.Build();

        Assert.NotEqual(first.Id, second.Id);
        Assert.Single(first.ReserveMovements);
        Assert.Single(second.ReserveMovements);
        Assert.Single(first.Payments);
        Assert.Single(second.Payments);
        Assert.Equal(1, second.Payments[0].Number);
    }

    private static void AssertMovement(ReserveMovement movement, CostType costType, ReserveMovementKind kind, decimal delta, decimal total)
    {
        Assert.Equal(costType, movement.CostType);
        Assert.Equal(kind, movement.Kind);
        Assert.Equal(delta, movement.Delta.Amount);
        Assert.Equal(total, movement.ResultingTotal.Amount);
    }

    private static void AssertHistory(Payment payment, PaymentStatus later)
    {
        Assert.Collection(
            payment.History,
            first =>
            {
                Assert.Null(first.From);
                Assert.Equal(PaymentStatus.Requested, first.To);
                Assert.Equal(payment.RequestedAt, first.OccurredAt);
                Assert.Equal(payment.RequestedBy, first.ActorId);
            },
            second =>
            {
                Assert.Equal(PaymentStatus.Requested, second.From);
                Assert.Equal(later, second.To);
                Assert.Equal(payment.RequestedAt + PaymentBuilder.StatusChangeDelay, second.OccurredAt);
                Assert.Equal(payment.RequestedBy, second.ActorId);
            });
    }
}
