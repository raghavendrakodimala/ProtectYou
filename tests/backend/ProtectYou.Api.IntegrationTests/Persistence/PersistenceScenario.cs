using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Api.IntegrationTests.Persistence;

/// <summary>How far <see cref="PersistenceScenario.LodgeAsync"/> takes a new claim; each step is committed.</summary>
internal enum ClaimStage
{
    /// <summary>Lodged and unassigned (version 1).</summary>
    Lodged,

    /// <summary>Picked up by the scenario's adjuster.</summary>
    PickedUp,

    /// <summary>Picked up, Indemnity reserve INR 50,000.00, approved.</summary>
    Approved,

    /// <summary>Approved, payment #1 (Indemnity, gross INR 20,000.00, to the claimant) requested.</summary>
    PaymentRequested,
}

/// <summary>
/// Committed test data for the persistence tests of T3.08 in <c>protectyou_test</c>: one adjuster, one policyholder and
/// one Indian motor policy (written through EF with the reflection builder, test project only, A-T2.06-4), and claims
/// lodged and moved through the Domain methods. Every step runs through the app's own <see cref="IUnitOfWork"/> and
/// <see cref="IClaimStore"/> in its own DI scope, with its audit event from <see cref="AuditEventFactory"/>. Unique
/// numbers and names, so the rows never collide with other tests of the run.
/// </summary>
internal sealed class PersistenceScenario
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Reason = "Persistence test reason text.";

    private static readonly Currency Inr = new("INR");
    private static readonly MarketCode India = new("IN");
    private static int nextNumber = Random.Shared.Next(100_000, 800_000);

    private PersistenceScenario(IServiceProvider services, BusinessDefaultsSnapshot defaults, Actor adjuster, PolicyTerms terms)
    {
        Services = services;
        Defaults = defaults;
        Adjuster = adjuster;
        Terms = terms;
    }

    /// <summary>The application's root services (scopes are created from it).</summary>
    public IServiceProvider Services { get; }

    /// <summary>The configured business defaults.</summary>
    public BusinessDefaultsSnapshot Defaults { get; }

    /// <summary>The scenario's adjuster.</summary>
    public Actor Adjuster { get; }

    /// <summary>The policy's terms.</summary>
    public PolicyTerms Terms { get; }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Writes and commits the reference rows.</summary>
    /// <param name="services">The application's root services.</param>
    /// <returns>The scenario.</returns>
    public static async Task<PersistenceScenario> CreateAsync(IServiceProvider services)
    {
        var defaults = services.GetRequiredService<IBusinessDefaults>().Current;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var user = Build<User>(
            (nameof(User.Id), Guid.CreateVersion7()),
            (nameof(User.Username), "pt-" + Guid.NewGuid().ToString("N")),
            (nameof(User.DisplayName), "Persistence Adjuster"),
            (nameof(User.Role), Role.Adjuster),
            (nameof(User.PasswordHash), "not-a-hash"));
        var holder = Build<Policyholder>((nameof(Policyholder.Id), Guid.CreateVersion7()), (nameof(Policyholder.Name), "Persistence Holder"));
        var policy = Build<DomainPolicy>(
            (nameof(DomainPolicy.Id), Guid.CreateVersion7()),
            (nameof(DomainPolicy.PolicyNumber), "PT-" + Guid.NewGuid().ToString("N")),
            (nameof(DomainPolicy.Line), LineOfBusiness.Motor),
            (nameof(DomainPolicy.Market), India),
            (nameof(DomainPolicy.Currency), Inr),
            (nameof(DomainPolicy.InceptionDate), today.AddDays(-100)),
            (nameof(DomainPolicy.ExpiryDate), today.AddDays(265)),
            (nameof(DomainPolicy.Excess), new Money(5000m, Inr)),
            (nameof(DomainPolicy.SumInsured), null),
            (nameof(DomainPolicy.PolicyholderId), holder.Id),
            (nameof(DomainPolicy.RiskObject), Build<RiskObject>(
                (nameof(RiskObject.Kind), RiskObjectKind.Vehicle),
                (nameof(RiskObject.Registration), "PT 01 AB 1234"),
                (nameof(RiskObject.Make), "Maruti"),
                (nameof(RiskObject.Model), "Swift"))));

        await using (var scope = services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            context.AddRange(user, holder, policy);
            await context.SaveChangesAsync(Cancellation);
        }

        return new PersistenceScenario(services, defaults, new Actor(user.Id, user.DisplayName, Role.Adjuster), policy.ToTerms());
    }

    /// <summary>A command context at the current instant (UTC).</summary>
    /// <returns>The context.</returns>
    public CommandContext Ctx()
    {
        var now = DateTimeOffset.UtcNow;
        return new CommandContext(now, DateOnly.FromDateTime(now.UtcDateTime), Defaults);
    }

    /// <summary>Lodges a claim on the policy and takes it to <paramref name="stage"/>, committing each step.</summary>
    /// <param name="stage">The last step.</param>
    /// <param name="lossDaysAgo">How many days before today the loss happened; above 100 the loss is before cover starts (coverage alert).</param>
    /// <returns>The claim's number.</returns>
    public async Task<ClaimNumber> LodgeAsync(ClaimStage stage, int lossDaysAgo = 5)
    {
        var number = ClaimNumber.Normalize($"IN-MOT-{Interlocked.Increment(ref nextNumber):D6}");
        var ctx = Ctx();
        var facts = new LodgeFacts(
            number,
            Terms.PolicyId,
            new Claimant(Guid.CreateVersion7(), "Persistence Claimant", "+91 00000 00000", "claimant@example.invalid", "1 Test Road"),
            new LossEvent("Rear bumper damaged in a car park.", ctx.Today.AddDays(-lossDaysAgo), "Test car park"),
            ctx.Now.AddDays(-1));
        var claim = Ok(Claim.Lodge(facts, Terms, ctx));

        await using (var scope = Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(CancellationToken.None);
            scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Add(claim);
            Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
        }

        if (stage >= ClaimStage.PickedUp)
        {
            await StepAsync(number, (c, terms, x) => c.PickUp(Adjuster, x));
        }

        if (stage >= ClaimStage.Approved)
        {
            await StepAsync(number, (c, terms, x) => c.SetReserve(Adjuster, CostType.Indemnity, "50000.00", Reason, x));
            await StepAsync(number, (c, terms, x) => c.Approve(Adjuster, terms, null, x));
        }

        if (stage >= ClaimStage.PaymentRequested)
        {
            await StepAsync(number, (c, terms, x) => RequestIndemnityPayment(c, terms, x));
        }

        return number;
    }

    /// <summary>Requests an Indemnity payment of gross INR 20,000.00 to the claimant.</summary>
    /// <param name="claim">The approved claim.</param>
    /// <param name="terms">The policy terms.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The command's result.</returns>
    public Result<ClaimDomainEvent> RequestIndemnityPayment(Claim claim, PolicyTerms terms, CommandContext ctx) =>
        claim.RequestPayment(
            Adjuster,
            new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, claim.Claimant.Id, null, "20000.00", null),
            new PayeeInfo(PayeeType.Claimant, claim.Claimant.Id, India, null),
            terms,
            ctx);

    /// <summary>Loads the claim in a new scope, runs one command and commits it with its audit event.</summary>
    /// <param name="number">The claim number.</param>
    /// <param name="act">The command.</param>
    /// <returns>A task that completes when the step is committed.</returns>
    public async Task StepAsync<TEvent>(ClaimNumber number, Func<Claim, PolicyTerms, CommandContext, Result<TEvent>> act)
        where TEvent : ClaimDomainEvent?
    {
        await using var scope = Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, Cancellation)
            ?? throw new InvalidOperationException("The claim was not found.");
        var ctx = Ctx();
        var domainEvent = Ok(act(loaded.Claim, loaded.Terms, ctx)) ?? throw new InvalidOperationException("The command changed nothing.");

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        unitOfWork.Add(AuditEventFactory.ForClaimEvent(loaded.Claim, domainEvent, Adjuster, ctx));
        Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
    }

    /// <summary>The value of a successful result; fails the test on a refusal.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The value.</returns>
    public static T Ok<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"Refused with {result.Error.Code}.");
        return result.Value;
    }

    /// <summary>Creates a Domain object through its private parameterless constructor and private setters (LD-15).</summary>
    private static T Build<T>(params (string Property, object? Value)[] values)
        where T : class
    {
        var instance = (T)(typeof(T).GetConstructor(Members, Type.EmptyTypes)
            ?? throw new InvalidOperationException($"{typeof(T).Name} has no parameterless constructor.")).Invoke(null);
        foreach (var (property, value) in values)
        {
            var setter = typeof(T).GetProperty(property, Members)?.GetSetMethod(nonPublic: true)
                ?? throw new InvalidOperationException($"{typeof(T).Name}.{property} has no setter.");
            setter.Invoke(instance, [value]);
        }

        return instance;
    }
}
