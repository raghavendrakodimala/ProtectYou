using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>
/// Arranges claims for the caseload list tests (T5.03 to T5.05) through the Domain commands and the real mapping, with one
/// policy per market and currency, so a list's rows, order and totals can be asserted from the facts that made them.
/// Claim numbers are unique per run; nothing here edits a row directly except the repairer and message a reply-owed case needs.
/// </summary>
internal sealed class CaseloadScenario
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Reason = "Caseload test reason text.";
    private static int nextNumber = Random.Shared.Next(100_000, 700_000);

    private readonly Dictionary<string, PolicyTerms> policies = [];

    public CaseloadScenario(IServiceProvider services, TimeProvider time)
    {
        Services = services;
        Time = time;
        Defaults = services.GetRequiredService<IBusinessDefaults>().Current;
    }

    public IServiceProvider Services { get; }

    public TimeProvider Time { get; }

    public BusinessDefaultsSnapshot Defaults { get; }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static Actor ActorOf(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new Actor(user.Id, user.DisplayName, user.Role);
    }

    public CommandContext Ctx()
    {
        var now = Time.GetUtcNow();
        return new CommandContext(now, DateOnly.FromDateTime(now.UtcDateTime), Defaults);
    }

    /// <summary>Lodges a claim reported <paramref name="reportedDaysAgo"/> days ago on a policy of the market.</summary>
    public async Task<ClaimNumber> LodgeAsync(string market, string claimant, double reportedDaysAgo = 1)
    {
        var terms = await PolicyAsync(market);
        var number = ClaimNumber.Normalize($"{market}-MOT-{Interlocked.Increment(ref nextNumber):D6}");
        var ctx = Ctx();
        var facts = new LodgeFacts(
            number,
            terms.PolicyId,
            new Claimant(Guid.CreateVersion7(), claimant, "+00 00000 00000", "claimant@example.invalid", "1 Test Road"),
            new LossEvent("Rear bumper damaged in a car park.", DateOnly.FromDateTime(ctx.Now.AddDays(-reportedDaysAgo).UtcDateTime).AddDays(-1), "Test car park"),
            ctx.Now.AddDays(-reportedDaysAgo));
        var claim = Ok(Claim.Lodge(facts, terms, ctx));

        await using var scope = Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(Cancellation);
        scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Add(claim);
        Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(Cancellation));
        return number;
    }

    public Task PickUpAsync(ClaimNumber number, Actor actor) =>
        StepAsync(number, actor, (c, terms, x) => c.PickUp(actor, x));

    public Task SetReserveAsync(ClaimNumber number, Actor actor, CostType type, string total) =>
        StepAsync(number, actor, (c, terms, x) => c.SetReserve(actor, type, total, Reason, x));

    public Task SetFollowUpAsync(ClaimNumber number, Actor actor, DateOnly date) =>
        StepAsync(number, actor, (c, terms, x) => c.SetFollowUpDate(actor, date, x));

    public Task WithdrawAsync(ClaimNumber number, Actor actor) =>
        StepAsync(
            number,
            actor,
            (c, terms, x) => c.Close(actor, new CloseRequest(ClosureOutcome.Withdrawn, null, null, "Claimant withdrew the claim.", null), terms, null, x));

    public Task DeclineAsync(ClaimNumber number, Actor actor, string declineReason) =>
        StepAsync(
            number,
            actor,
            (c, terms, x) => c.Close(
                actor,
                new CloseRequest(ClosureOutcome.Declined, declineReason, "The loss is not covered by the policy.", null, null),
                terms,
                null,
                x));

    /// <summary>
    /// Approves the claim, then requests and sends one Indemnity payment to the claimant, which the bank simulation confirms
    /// (the policy excess comes off the gross, so paid is gross less excess).
    /// </summary>
    public async Task PayIndemnityAsync(ClaimNumber number, Actor actor, string gross)
    {
        await StepAsync(number, actor, (c, terms, x) => c.Approve(actor, terms, null, x));
        await StepAsync(
            number,
            actor,
            (c, terms, x) => c.RequestPayment(
                actor,
                new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, c.Claimant.Id, null, gross, null),
                new PayeeInfo(PayeeType.Claimant, c.Claimant.Id, c.Market, null),
                terms,
                x));
        await StepAsync(number, actor, (c, terms, x) => c.SendPayment(actor, 1, "SIM-" + Guid.NewGuid().ToString("N")[..16], null, terms, x));
    }

    /// <summary>Approves the claim and requests one Indemnity payment to the claimant, left waiting to be sent (payment number 1).</summary>
    public async Task RequestIndemnityPaymentAsync(ClaimNumber number, Actor actor, string gross)
    {
        await StepAsync(number, actor, (c, terms, x) => c.Approve(actor, terms, null, x));
        await StepAsync(
            number,
            actor,
            (c, terms, x) => c.RequestPayment(
                actor,
                new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, c.Claimant.Id, null, gross, null),
                new PayeeInfo(PayeeType.Claimant, c.Claimant.Id, c.Market, null),
                terms,
                x));
    }

    /// <summary>Records the simulated bank rejection of payment number 1, which becomes Failed.</summary>
    public Task RejectPaymentAsync(ClaimNumber number, Actor actor) =>
        StepAsync(number, actor, (c, terms, x) => c.SimulateBankRejection(actor, 1, x));

    /// <summary>Reopens a closed claim with the reason; the actor becomes its assignee.</summary>
    public Task ReopenAsync(ClaimNumber number, Actor actor, string reason) =>
        StepAsync(number, actor, (c, terms, x) => c.Reopen(actor, reason, x));

    /// <summary>Closes a claim with a Confirmed Indemnity payment as Settled.</summary>
    public Task SettleAsync(ClaimNumber number, Actor actor) =>
        StepAsync(
            number,
            actor,
            (c, terms, x) => c.Close(actor, new CloseRequest(ClosureOutcome.Settled, null, null, null, null), terms, null, x));

    /// <summary>Logs an inbound repairer reply on the claim, which makes the reply-owed flag hold (DOM-36(b)).</summary>
    public async Task LogReplyAsync(ClaimNumber number, Actor actor)
    {
        await using var scope = Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, Cancellation)
            ?? throw new InvalidOperationException("The claim was not found.");
        var repairer = Repairer.Create(Guid.CreateVersion7(), "Caseload Repairer " + Guid.NewGuid().ToString("N"), RepairerType.MotorRepairer, loaded.Claim.Market);
        context.Add(repairer);
        var message = Ok(Message.LogInbound(loaded.Claim.Id, loaded.Claim.Market, repairer, "We have inspected the vehicle.", actor, Ctx()));
        context.Add(message);
        await context.SaveChangesAsync(Cancellation);
    }

    public static T Ok<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"Refused with {result.Error.Code}.");
        return result.Value;
    }

    private async Task StepAsync<TEvent>(ClaimNumber number, Actor actor, Func<Claim, PolicyTerms, CommandContext, Result<TEvent>> act)
        where TEvent : ClaimDomainEvent?
    {
        await using var scope = Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, Cancellation)
            ?? throw new InvalidOperationException("The claim was not found.");
        var ctx = Ctx();
        var domainEvent = Ok(act(loaded.Claim, loaded.Terms, ctx)) ?? throw new InvalidOperationException("The command changed nothing.");

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(Cancellation);
        unitOfWork.Add(AuditEventFactory.ForClaimEvent(loaded.Claim, domainEvent, actor, ctx));
        Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(Cancellation));
    }

    private async Task<PolicyTerms> PolicyAsync(string market)
    {
        if (policies.TryGetValue(market, out var existing))
        {
            return existing;
        }

        var code = new MarketCode(market);
        var currency = Defaults.Markets[code].Currency;
        var today = DateOnly.FromDateTime(Time.GetUtcNow().UtcDateTime);
        var holder = Build<Policyholder>((nameof(Policyholder.Id), Guid.CreateVersion7()), (nameof(Policyholder.Name), "Caseload Holder"));
        var policy = Build<DomainPolicy>(
            (nameof(DomainPolicy.Id), Guid.CreateVersion7()),
            (nameof(DomainPolicy.PolicyNumber), "CL-" + Guid.NewGuid().ToString("N")),
            (nameof(DomainPolicy.Line), LineOfBusiness.Motor),
            (nameof(DomainPolicy.Market), code),
            (nameof(DomainPolicy.Currency), currency),
            (nameof(DomainPolicy.InceptionDate), today.AddDays(-100)),
            (nameof(DomainPolicy.ExpiryDate), today.AddDays(265)),
            (nameof(DomainPolicy.Excess), new Money(500m, currency)),
            (nameof(DomainPolicy.SumInsured), null),
            (nameof(DomainPolicy.PolicyholderId), holder.Id),
            (nameof(DomainPolicy.RiskObject), Build<RiskObject>(
                (nameof(RiskObject.Kind), RiskObjectKind.Vehicle),
                (nameof(RiskObject.Registration), "CL 01 AB 1234"),
                (nameof(RiskObject.Make), "Maruti"),
                (nameof(RiskObject.Model), "Swift"))));

        await using (var scope = Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            context.AddRange(holder, policy);
            await context.SaveChangesAsync(Cancellation);
        }

        var terms = policy.ToTerms();
        policies[market] = terms;
        return terms;
    }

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
