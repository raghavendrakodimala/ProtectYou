using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Logging;
using ProtectYou.Infrastructure.Persistence;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Infrastructure.Seeding;

/// <summary>
/// The demo seed (design.md Seed outline, "Reference seed of T3.04"; HLD-6.12; FR-129…FR-131; Security step 4 "reseed
/// and the table list" and step 4b). Seeds the three users and the reference data of the six configured markets from
/// <see cref="SeedScenarioCatalogue"/>, every row created through its Domain factory (LLD-2.3 "Creating persisted
/// reference and audit rows from code") and added through <see cref="WorkbenchDbContext"/>, inside one transaction:
/// one <see cref="IUnitOfWork.BeginAsync"/> and one <see cref="IUnitOfWork.CommitAsync"/>. Then the seeded claims
/// (T4.01): each is created by <c>Claim.Lodge</c> and taken to its state by the aggregate methods with back-dated
/// <see cref="CommandContext"/> instants, in the CP-7 order (code audit T3.08a item 1): the audit event from
/// <see cref="AuditEventFactory.ForClaimEvent"/>, then <see cref="LetterWriter.Write"/>, then
/// <see cref="IUnitOfWork.SaveAsync"/>, so every seeded record has its audit event and every seeded letter is rendered
/// in the default language. T4.02 adds the scenario policies, the Duplicate and Declined closes, the approval with a
/// coverage override and the further-claims steps (reopen, take over, cancel payment, simulated bank rejection), each
/// through the same CP-7 order. Scoped.
/// </summary>
/// <remarks>
/// Dates are relative to the business today of each market at seed time (FR-130). The demo password comes from
/// <c>Demo:Password</c> (validated at start-up, step 3) and is hashed by <see cref="PasswordHasher{TUser}"/>; it is never
/// logged. Policy currencies come from the configured markets and every amount is checked against the configured minor
/// units of its currency. A refused or no-change seeded command is a programming error in the catalogue and throws, so
/// the whole seed rolls back. Confirmed payments take their reference from <see cref="IPaymentReferenceGenerator"/>.
/// </remarks>
public sealed class DemoSeeder(
    WorkbenchDbContext context,
    IUnitOfWork unitOfWork,
    IBusinessDefaults businessDefaults,
    LetterWriter letterWriter,
    IPaymentReferenceGenerator referenceGenerator,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<DemoSeeder> logger)
{
    /// <summary>
    /// Seeds the database when it is empty, that is when <c>identity.users</c> has no row (step 4b); a non-empty
    /// database is untouched (no row read beyond the emptiness check). Logs <see cref="PersistenceLog.SeedCompleted"/>
    /// once when it seeds.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns><see langword="true"/> when the database was seeded.</returns>
    public async Task<bool> SeedIfEmptyAsync(CancellationToken ct)
    {
        if (await context.Users.AsNoTracking().AnyAsync(ct))
        {
            return false;
        }

        var counts = await SeedAsync(ct);
        PersistenceLog.SeedCompleted(logger, counts.Users, counts.Policyholders, counts.Policies, counts.Repairers, counts.Vendors, counts.Claims);
        return true;
    }

    /// <summary>
    /// Adds the whole seed in one transaction. The caller guarantees an empty database (seed-if-empty, or the
    /// <c>reseed</c> truncate). A failure rolls back, so the database stays empty.
    /// </summary>
    /// <param name="ct">The cancellation token; not used after <see cref="IUnitOfWork.BeginAsync"/> (R8-1).</param>
    /// <returns>The numbers of seeded rows.</returns>
    /// <exception cref="InvalidOperationException">The configuration lacks a seeded market or currency, or the commit did not save.</exception>
    internal async Task<SeedCounts> SeedAsync(CancellationToken ct)
    {
        var password = configuration["Demo:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            // Step 3 refuses a start without it; this guards a direct call.
            throw new InvalidOperationException("Demo:Password is not set.");
        }

        var defaults = businessDefaults.Current;
        var now = timeProvider.GetUtcNow();

        await unitOfWork.BeginAsync(ct);
        try
        {
            var hasher = new PasswordHasher<User>();
            foreach (var seed in SeedScenarioCatalogue.Users)
            {
                context.Users.Add(User.Create(seed.Id, seed.Username, seed.DisplayName, seed.Role, u => hasher.HashPassword(u, password)));
            }

            var policyholders = 0;
            var policies = 0;
            var repairers = 0;
            var vendors = 0;
            var seededMarkets = new Dictionary<string, SeededMarket>(StringComparer.Ordinal);
            foreach (var market in SeedScenarioCatalogue.Markets)
            {
                var code = new MarketCode(market.Code);
                if (!defaults.Markets.TryGetValue(code, out var marketDefaults))
                {
                    throw new InvalidOperationException($"The seeded market {market.Code} is not configured in BusinessDefaults:Markets.");
                }

                var motorRepairer = Repairer.Create(market.MotorRepairer.Id, market.MotorRepairer.Name, RepairerType.MotorRepairer, code);
                var propertyContractor = Repairer.Create(market.PropertyContractor.Id, market.PropertyContractor.Name, RepairerType.PropertyContractor, code);
                context.Repairers.Add(motorRepairer);
                context.Repairers.Add(propertyContractor);
                repairers += 2;

                var marketVendors = new List<Vendor>(market.Vendors.Count);
                foreach (var vendor in market.Vendors)
                {
                    var created = Vendor.Create(vendor.Id, vendor.Name, vendor.Type, code);
                    context.Vendors.Add(created);
                    marketVendors.Add(created);
                    vendors++;
                }

                var today = BusinessCalendar.Today(now, marketDefaults);
                var motorTerms = AddPolicy(market.MotorPolicy, LineOfBusiness.Motor, marketDefaults, defaults.Currencies, today);
                var propertyTerms = AddPolicy(market.PropertyPolicy, LineOfBusiness.Property, marketDefaults, defaults.Currencies, today);
                policyholders += 2;
                policies += 2;
                seededMarkets.Add(market.Code, new SeededMarket(marketDefaults, motorTerms, propertyTerms, motorRepairer, propertyContractor, marketVendors));
            }

            // Scenario policies (T4.02; "Reference seed of T3.04"), through the same path as the base policies.
            var scenarioTerms = new Dictionary<Guid, PolicyTerms>();
            foreach (var scenario in SeedScenarioCatalogue.ScenarioPolicies)
            {
                var market = seededMarkets.GetValueOrDefault(scenario.Market)
                    ?? throw new InvalidOperationException($"The scenario policy {scenario.Policy.PolicyNumber} names the unseeded market {scenario.Market}.");
                var today = BusinessCalendar.Today(now, market.Defaults);
                scenarioTerms.Add(scenario.Policy.Id, AddPolicy(scenario.Policy, scenario.Line, market.Defaults, defaults.Currencies, today));
                policyholders++;
                policies++;
            }

            // Token-free from BeginAsync on (R8-1): the seed is never left half-done by a cancellation.
            await SaveAsync();

            var seededClaims = new Dictionary<string, Claim>(StringComparer.Ordinal);
            foreach (var claim in SeedScenarioCatalogue.Claims)
            {
                var market = seededMarkets.GetValueOrDefault(claim.Market)
                    ?? throw new InvalidOperationException($"The seeded claim {claim.Number} names the unseeded market {claim.Market}.");
                seededClaims.Add(claim.Number, await SeedClaimAsync(claim, market, TermsOf(claim, market, scenarioTerms), seededClaims, defaults, now));
            }

            var outcome = await unitOfWork.CommitAsync(CancellationToken.None);
            if (outcome is not SaveOutcome.Saved)
            {
                throw new InvalidOperationException($"The seed was not saved: {outcome}.");
            }

            return new SeedCounts(
                SeedScenarioCatalogue.Users.Count,
                policyholders,
                policies,
                repairers,
                vendors,
                SeedScenarioCatalogue.Claims.Count);
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// The terms of the policy a seeded claim is made under: the scenario policy it names, which must be of its market
    /// and line, or otherwise its market's base policy of its line.
    /// </summary>
    private static PolicyTerms TermsOf(SeedClaim seed, SeededMarket market, IReadOnlyDictionary<Guid, PolicyTerms> scenarioTerms)
    {
        if (seed.PolicyId is not { } policyId)
        {
            return seed.Line == LineOfBusiness.Motor ? market.MotorTerms : market.PropertyTerms;
        }

        var terms = scenarioTerms.GetValueOrDefault(policyId)
            ?? throw new InvalidOperationException($"The seeded claim {seed.Number} names the unseeded policy {policyId}.");
        return terms.Line == seed.Line && terms.Market.Value == seed.Market
            ? terms
            : throw new InvalidOperationException($"The seeded claim {seed.Number} names a policy of another market or line.");
    }

    /// <summary>
    /// Lodges one seeded claim and runs its steps (design.md Seed outline; FR-130, FR-132). Each step runs at
    /// <c>now − Ago</c> with the market's business today at that instant; the steps must be in time order, after the
    /// report. Each step is saved on its own, as a command is. A Duplicate close (code audit T4.01 follow-up (a)) takes
    /// its original from the claims seeded before it and adds the original's <c>DuplicateRecorded</c> event after the
    /// letters, before the save (code audit T3.08a item 1).
    /// </summary>
    /// <returns>The seeded claim.</returns>
    private async Task<Claim> SeedClaimAsync(
        SeedClaim seed,
        SeededMarket market,
        PolicyTerms terms,
        IReadOnlyDictionary<string, Claim> seededClaims,
        BusinessDefaultsSnapshot defaults,
        DateTimeOffset now)
    {
        var today = BusinessCalendar.Today(now, market.Defaults);
        var reportedAt = now - seed.ReportedAgo;
        var claimant = new Claimant(seed.Claimant.Id, seed.Claimant.Name, seed.Claimant.Phone, seed.Claimant.Email, seed.Claimant.Address);
        var loss = new LossEvent(seed.LossDescription, today.AddDays(-seed.LossDaysAgo), seed.LossLocation);
        var facts = new LodgeFacts(ClaimNumber.Normalize(seed.Number), terms.PolicyId, claimant, loss, reportedAt);
        var claim = Succeeded(Claim.Lodge(facts, terms, Context(reportedAt, market, defaults)), seed.Number);
        context.Add(claim);
        await SaveAsync();

        var previous = seed.ReportedAgo;
        foreach (var step in seed.Steps)
        {
            if (step.Ago >= previous)
            {
                throw new InvalidOperationException($"The steps of the seeded claim {seed.Number} are not in time order.");
            }

            previous = step.Ago;
            var ctx = Context(now - step.Ago, market, defaults);
            var actor = new Actor(step.By.Id, step.By.DisplayName, step.By.Role);
            if (step is SeedRepairerMessage message)
            {
                AddRepairerMessage(claim, message, market, actor, ctx);
            }
            else
            {
                var original = step is SeedClose { OriginalNumber: { } originalNumber }
                    ? DuplicateCandidateOf(originalNumber, seededClaims, seed.Number)
                    : null;
                var domainEvent = RunCommand(claim, step, terms, market, original, today, actor, ctx);
                var auditEvent = AuditEventFactory.ForClaimEvent(claim, domainEvent, actor, ctx);
                unitOfWork.Add(auditEvent);
                letterWriter.Write(domainEvent, auditEvent, ctx);
                if (original is not null)
                {
                    unitOfWork.Add(AuditEventFactory.DuplicateRecorded(original, claim, auditEvent.Id, actor, ctx));
                }
            }

            await SaveAsync();
        }

        return claim;
    }

    /// <summary>
    /// The original of a seeded Duplicate close, built from the claim seeded earlier in catalogue order as
    /// <see cref="IClaimStore"/> would load it (id, policy, current closure outcome, number); a missing original throws.
    /// </summary>
    private static DuplicateCandidate DuplicateCandidateOf(string originalNumber, IReadOnlyDictionary<string, Claim> seededClaims, string claimNumber)
    {
        var original = seededClaims.GetValueOrDefault(originalNumber)
            ?? throw new InvalidOperationException($"The seeded claim {claimNumber} names the original {originalNumber}, which is not seeded before it.");
        return new DuplicateCandidate(original.Id, original.PolicyId, original.Closure?.Outcome, original.Number);
    }

    /// <summary>Runs one aggregate command of a seeded claim; a refusal or a no-change outcome throws.</summary>
    private ClaimDomainEvent RunCommand(
        Claim claim,
        SeedStep step,
        PolicyTerms terms,
        SeededMarket market,
        DuplicateCandidate? original,
        DateOnly today,
        Actor actor,
        CommandContext ctx)
    {
        var number = claim.Number.Value;
        var minorUnits = ctx.Defaults.Currencies.MinorUnits(claim.Currency);
        return step switch
        {
            SeedPickUp => Succeeded(claim.PickUp(actor, ctx), number),
            SeedSetReserve reserve => Changed(
                claim.SetReserve(actor, reserve.CostType, AmountText(reserve.Total, claim.Currency, minorUnits), reserve.Reason, ctx),
                number),
            SeedAskForInformation ask => Succeeded(
                claim.AskForInformation(actor, ask.Reason, today.AddDays(ask.FollowUpDaysFromToday), ctx),
                number),
            SeedApprove approve => Succeeded(claim.Approve(actor, terms, approve.OverrideReason, ctx), number),
            SeedRequestPayment request => RequestPayment(claim, request, terms, market, minorUnits, actor, ctx),
            SeedSendPayment send => SendPayment(claim, send, terms, market, actor, ctx),
            SeedClose close => Succeeded(
                claim.Close(
                    actor,
                    new CloseRequest(close.Outcome, close.DeclineReasonCode, close.CustomerExplanation, close.ReasonText, close.OriginalNumber),
                    terms,
                    original,
                    ctx),
                number),
            SeedReopen reopen => Succeeded(claim.Reopen(actor, reopen.Reason, ctx), number),
            SeedTakeOver takeOver => Succeeded(claim.TakeOver(actor, takeOver.Reason, ctx), number),
            SeedCancelPayment cancel => Changed(claim.CancelPayment(actor, cancel.PaymentNumber, cancel.Reason, ctx), number),
            SeedSimulateBankRejection rejection => Succeeded(claim.SimulateBankRejection(actor, rejection.PaymentNumber, ctx), number),
            _ => throw new InvalidOperationException($"The seed step {step.GetType().Name} is not a claim command."),
        };
    }

    private static ClaimDomainEvent RequestPayment(
        Claim claim,
        SeedRequestPayment request,
        PolicyTerms terms,
        SeededMarket market,
        int minorUnits,
        Actor actor,
        CommandContext ctx)
    {
        var payee = PayeeOf(claim, request.Payee, market);
        var instruction = new PaymentInstruction(
            request.CostType,
            payee.Type,
            payee.Id,
            request.Label,
            AmountText(request.Gross, claim.Currency, minorUnits),
            RetryOfPaymentNumber: null);
        return Succeeded(claim.RequestPayment(actor, instruction, payee, terms, ctx), claim.Number.Value);
    }

    private ClaimDomainEvent SendPayment(Claim claim, SeedSendPayment send, PolicyTerms terms, SeededMarket market, Actor actor, CommandContext ctx)
    {
        var payment = claim.Payments.FirstOrDefault(p => p.Number == send.PaymentNumber)
            ?? throw new InvalidOperationException($"The seeded claim {claim.Number} has no payment {send.PaymentNumber}.");
        var repairerName = payment.PayeeType == PayeeType.Repairer ? RepairerById(market, payment.PayeeId).Name : null;
        var reference = referenceGenerator.NextReference(claim.Number, send.PaymentNumber);
        return Changed(claim.SendPayment(actor, send.PaymentNumber, reference, repairerName, terms, ctx), claim.Number.Value);
    }

    /// <summary>Adds a repairer message and its audit event (the append order of LLD-2.10: row, then event).</summary>
    private void AddRepairerMessage(Claim claim, SeedRepairerMessage seed, SeededMarket market, Actor actor, CommandContext ctx)
    {
        var repairer = RepairerOf(market, seed.Repairer);
        var message = Succeeded(
            seed.Direction switch
            {
                MessageDirection.Outbound => Message.CreateOutbound(claim.Id, claim.Market, repairer, seed.Text, actor, ctx),
                MessageDirection.Inbound => Message.LogInbound(claim.Id, claim.Market, repairer, seed.Text, actor, ctx),
                _ => throw new InvalidOperationException($"The seeded message direction {seed.Direction} is not defined."),
            },
            claim.Number.Value);
        unitOfWork.Add(message);
        unitOfWork.Add(AuditEventFactory.RepairerMessage(message, actor, ctx));
    }

    /// <summary>The payee a seeded payment names, as Application would load it (CP-4).</summary>
    private static PayeeInfo PayeeOf(Claim claim, SeedParty party, SeededMarket market) => party switch
    {
        SeedParty.Claimant => new PayeeInfo(PayeeType.Claimant, claim.Claimant.Id, claim.Market, null),
        SeedParty.MotorRepairer or SeedParty.PropertyContractor => RepairerPayee(RepairerOf(market, party)),
        SeedParty.Surveyor or SeedParty.Assessor or SeedParty.Legal => VendorPayee(VendorOf(market, party)),
        _ => throw new InvalidOperationException($"The seeded party {party} is not defined."),
    };

    private static PayeeInfo RepairerPayee(Repairer repairer) => new(PayeeType.Repairer, repairer.Id, repairer.Market, null);

    private static PayeeInfo VendorPayee(Vendor vendor) => new(PayeeType.Vendor, vendor.Id, vendor.Market, vendor.Type.ToString());

    private static Repairer RepairerOf(SeededMarket market, SeedParty party) => party switch
    {
        SeedParty.MotorRepairer => market.MotorRepairer,
        SeedParty.PropertyContractor => market.PropertyContractor,
        _ => throw new InvalidOperationException($"The seeded party {party} is not a repairer."),
    };

    private static Repairer RepairerById(SeededMarket market, Guid id) =>
        market.MotorRepairer.Id == id ? market.MotorRepairer
        : market.PropertyContractor.Id == id ? market.PropertyContractor
        : throw new InvalidOperationException($"The repairer {id} is not seeded in the market.");

    private static Vendor VendorOf(SeededMarket market, SeedParty party)
    {
        var type = party switch
        {
            SeedParty.Surveyor => VendorType.Surveyor,
            SeedParty.Assessor => VendorType.Assessor,
            SeedParty.Legal => VendorType.Legal,
            _ => throw new InvalidOperationException($"The seeded party {party} is not a vendor."),
        };
        return market.Vendors.FirstOrDefault(v => v.Type == type)
            ?? throw new InvalidOperationException($"The market has no seeded {type} vendor.");
    }

    /// <summary>A back-dated command context: the instant and the market's business today at that instant.</summary>
    private static CommandContext Context(DateTimeOffset at, SeededMarket market, BusinessDefaultsSnapshot defaults) =>
        new(at, BusinessCalendar.Today(at, market.Defaults), defaults);

    /// <summary>Saves the pending rows inside the seed's transaction (token-free, R8-1).</summary>
    private async Task SaveAsync()
    {
        var outcome = await unitOfWork.SaveAsync(CancellationToken.None);
        if (outcome is not SaveOutcome.Saved)
        {
            throw new InvalidOperationException($"The seed was not saved: {outcome}.");
        }
    }

    /// <summary>An amount as the plain invariant decimal string a command takes, refused when it does not fit the minor units.</summary>
    private static string AmountText(decimal amount, Currency currency, int minorUnits) =>
        Amount(amount, currency, minorUnits).Amount.ToString("F" + minorUnits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>The value of a successful seeded command; a refusal is a programming error in the catalogue.</summary>
    private static T Succeeded<T>(Result<T> result, string claimNumber) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"A seeded step of claim {claimNumber} was refused with {result.Error.Code}.");

    /// <summary>The event of a seeded command that may record nothing; a no-change outcome is a programming error.</summary>
    private static ClaimDomainEvent Changed(Result<ClaimDomainEvent?> result, string claimNumber) =>
        Succeeded(result, claimNumber) ?? throw new InvalidOperationException($"A seeded step of claim {claimNumber} changed nothing.");

    private PolicyTerms AddPolicy(SeedPolicy seed, LineOfBusiness line, MarketDefaults market, CurrencyTable currencies, DateOnly today)
    {
        var currency = market.Currency;
        var minorUnits = currencies.MinorUnits(currency);

        // Base cover: inception today − 180 days, one year. A scenario policy whose cover ended in the past: expiry
        // today − n days, inception one year earlier.
        var (inception, expiry) = seed.ExpiredDaysAgo is { } expiredDaysAgo
            ? (today.AddDays(-expiredDaysAgo).AddYears(-1).AddDays(1), today.AddDays(-expiredDaysAgo))
            : (today.AddDays(-SeedScenarioCatalogue.BasePolicyInceptionDaysAgo), today.AddDays(-SeedScenarioCatalogue.BasePolicyInceptionDaysAgo).AddYears(1).AddDays(-1));
        var terms = new PolicyTerms(
            seed.Id,
            line,
            market.Code,
            currency,
            inception,
            expiry,
            cancellationDate: null,
            excess: Amount(seed.Excess, currency, minorUnits));

        var riskObject = line == LineOfBusiness.Motor
            ? RiskObject.Vehicle(Required(seed.Registration), Required(seed.Make), Required(seed.Model))
            : RiskObject.Property(Required(seed.Address));
        var sumInsured = seed.SumInsured is { } amount ? Amount(amount, currency, minorUnits) : null;

        context.Policyholders.Add(Policyholder.Create(seed.PolicyholderId, seed.PolicyholderName));
        context.Policies.Add(DomainPolicy.Create(terms, seed.PolicyNumber, seed.PolicyholderId, riskObject, sumInsured));
        return terms;
    }

    /// <summary>An amount in the currency, refused when it has more decimals than the configured minor units.</summary>
    private static Money Amount(decimal amount, Currency currency, int minorUnits)
    {
        if (decimal.Round(amount, minorUnits) != amount)
        {
            throw new InvalidOperationException($"The seeded amount does not fit the {minorUnits} minor units of {currency}.");
        }

        return new Money(amount, currency);
    }

    private static string Required(string? value) =>
        value ?? throw new InvalidOperationException("A seeded risk object lacks a value its kind needs.");

    /// <summary>The numbers of rows one seed added (counts only, for the log and the completion line).</summary>
    /// <param name="Users">Staff users.</param>
    /// <param name="Policyholders">Policyholders.</param>
    /// <param name="Policies">Policies.</param>
    /// <param name="Repairers">Repairers.</param>
    /// <param name="Vendors">Vendors.</param>
    /// <param name="Claims">Claims.</param>
    public sealed record SeedCounts(int Users, int Policyholders, int Policies, int Repairers, int Vendors, int Claims);

    /// <summary>The seeded reference rows of one market that the seeded claims use.</summary>
    /// <param name="Defaults">The market's configured defaults.</param>
    /// <param name="MotorTerms">The terms of the motor base policy.</param>
    /// <param name="PropertyTerms">The terms of the property base policy.</param>
    /// <param name="MotorRepairer">The motor repairer.</param>
    /// <param name="PropertyContractor">The property contractor.</param>
    /// <param name="Vendors">One vendor of each type.</param>
    private sealed record SeededMarket(
        MarketDefaults Defaults,
        PolicyTerms MotorTerms,
        PolicyTerms PropertyTerms,
        Repairer MotorRepairer,
        Repairer PropertyContractor,
        IReadOnlyList<Vendor> Vendors);
}
