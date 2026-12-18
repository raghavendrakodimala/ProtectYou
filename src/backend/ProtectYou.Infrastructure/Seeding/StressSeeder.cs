using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Infrastructure.Seeding;

/// <summary>
/// The optional stress dataset D2 (design.md "Stress dataset D2", Q-03; NFR-12e; HLD-6.12; T8.10). Runs only from
/// <c>reseed --dataset d2</c>, after <see cref="DemoSeeder"/> has seeded D1, and adds synthetic claims until the database
/// holds <see cref="TargetClaims"/> claims with about <see cref="EventsPerClaim"/> audit events each. Every claim is
/// created by <c>Claim.Lodge</c> and taken to its state by the aggregate methods, each event through
/// <see cref="AuditEventFactory"/> and <see cref="LetterWriter"/> in the same order as <see cref="DemoSeeder"/> (CP-7), so
/// every event, balance and flag is real. Deterministic: a fixed <see cref="Random"/> seed and a fixed claim index decide
/// every choice; the instants are relative to the seed's now. Fictional names and loss descriptions come from
/// <see cref="SeedScenarioCatalogue"/>. About 60 % of the claims stay open and 40 % close Settled; all six markets and
/// both lines are used. Commits in batches of <see cref="BatchSize"/> claims, one transaction each. Scoped.
/// </summary>
/// <remarks>
/// A claim's audit events are its commands (pick up, reserve movements, approval, payment request and send, close) and
/// repairer messages; messages fill each claim up to <see cref="EventsPerClaim"/>. The claims are made under their
/// market's base policy of their line (the terms are rebuilt as <see cref="DemoSeeder"/> adds them).
/// </remarks>
public sealed class StressSeeder(
    WorkbenchDbContext context,
    IUnitOfWork unitOfWork,
    IBusinessDefaults businessDefaults,
    LetterWriter letterWriter,
    IPaymentReferenceGenerator referenceGenerator,
    TimeProvider timeProvider)
{
    /// <summary>The number of claims the database holds after the stress seed (NFR-12).</summary>
    public const int TargetClaims = 5_000;

    /// <summary>The number of audit events each stress claim gets, about.</summary>
    public const int EventsPerClaim = 50;

    /// <summary>Claims per transaction.</summary>
    public const int BatchSize = 100;

    private const int FixedRandomSeed = 20_261_218;
    private const int FirstClaimSerial = 500_000;
    private const int ReserveAdjustments = 6;
    private static readonly TimeSpan StepSpacing = TimeSpan.FromMinutes(20);

    /// <summary>
    /// Adds claims until <see cref="TargetClaims"/> claims exist; does nothing when the database already holds that many.
    /// A failure rolls back the open batch.
    /// </summary>
    /// <param name="ct">The cancellation token; not used after the first <see cref="IUnitOfWork.BeginAsync"/> (R8-1).</param>
    /// <returns>The number of claims in the database afterwards.</returns>
    /// <exception cref="InvalidOperationException">A market is not configured, or a seeded step was refused or not saved.</exception>
    public async Task<int> SeedAsync(CancellationToken ct)
    {
        var existing = await context.Set<Claim>().AsNoTracking().CountAsync(ct);
        var toCreate = TargetClaims - existing;
        if (toCreate <= 0)
        {
            return existing;
        }

        // Nothing of the D1 seed is needed in the tracker any more.
        context.ChangeTracker.Clear();

        var defaults = businessDefaults.Current;
        var now = timeProvider.GetUtcNow();
        var random = new Random(FixedRandomSeed);
        var markets = BuildMarkets(defaults, now);
        var pools = new Pools(SeedScenarioCatalogue.Claims);

        for (var first = 0; first < toCreate; first += BatchSize)
        {
            await unitOfWork.BeginAsync(ct);
            try
            {
                var last = Math.Min(first + BatchSize, toCreate);
                for (var index = first; index < last; index++)
                {
                    await SeedClaimAsync(index, markets[index % markets.Count], pools, defaults, now, random);
                }

                var outcome = await unitOfWork.CommitAsync(CancellationToken.None);
                if (outcome is not SaveOutcome.Saved)
                {
                    throw new InvalidOperationException($"The stress seed was not saved: {outcome}.");
                }
            }
            catch
            {
                await unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }

            context.ChangeTracker.Clear();
        }

        return TargetClaims;
    }

    private static List<StressMarket> BuildMarkets(BusinessDefaultsSnapshot defaults, DateTimeOffset now)
    {
        var markets = new List<StressMarket>(SeedScenarioCatalogue.Markets.Count);
        foreach (var market in SeedScenarioCatalogue.Markets)
        {
            var code = new MarketCode(market.Code);
            if (!defaults.Markets.TryGetValue(code, out var marketDefaults))
            {
                throw new InvalidOperationException($"The seeded market {market.Code} is not configured in BusinessDefaults:Markets.");
            }

            var today = BusinessCalendar.Today(now, marketDefaults);
            markets.Add(new StressMarket(
                market.Code,
                marketDefaults,
                TermsOf(market.MotorPolicy, LineOfBusiness.Motor, marketDefaults, defaults.Currencies, today),
                TermsOf(market.PropertyPolicy, LineOfBusiness.Property, marketDefaults, defaults.Currencies, today),
                market.MotorPolicy.Excess,
                market.PropertyPolicy.Excess,
                Repairer.Create(market.MotorRepairer.Id, market.MotorRepairer.Name, RepairerType.MotorRepairer, code),
                Repairer.Create(market.PropertyContractor.Id, market.PropertyContractor.Name, RepairerType.PropertyContractor, code)));
        }

        return markets;
    }

    /// <summary>The terms of a base policy, as <see cref="DemoSeeder"/> adds it: inception 180 days before the business today, one year.</summary>
    private static PolicyTerms TermsOf(SeedPolicy seed, LineOfBusiness line, MarketDefaults market, CurrencyTable currencies, DateOnly today)
    {
        var minorUnits = currencies.MinorUnits(market.Currency);
        if (decimal.Round(seed.Excess, minorUnits) != seed.Excess)
        {
            throw new InvalidOperationException($"The seeded excess does not fit the {minorUnits} minor units of {market.Currency}.");
        }

        var inception = today.AddDays(-SeedScenarioCatalogue.BasePolicyInceptionDaysAgo);
        return new PolicyTerms(
            seed.Id,
            line,
            market.Code,
            market.Currency,
            inception,
            inception.AddYears(1).AddDays(-1),
            cancellationDate: null,
            excess: new Money(seed.Excess, market.Currency));
    }

    /// <summary>
    /// Lodges claim number <paramref name="index"/> and runs its commands and messages in the CP-7 order, then saves it
    /// inside the open batch. The profile by index: 40 % close Settled, the rest are open in equal parts Lodged,
    /// InAssessment and Approved.
    /// </summary>
    private async Task SeedClaimAsync(
        int index,
        StressMarket market,
        Pools pools,
        BusinessDefaultsSnapshot defaults,
        DateTimeOffset now,
        Random random)
    {
        var line = (index / SeedScenarioCatalogue.Markets.Count) % 2 == 0 ? LineOfBusiness.Motor : LineOfBusiness.Property;
        var terms = line == LineOfBusiness.Motor ? market.MotorTerms : market.PropertyTerms;
        var excess = line == LineOfBusiness.Motor ? market.MotorExcess : market.PropertyExcess;
        var repairer = line == LineOfBusiness.Motor ? market.MotorRepairer : market.PropertyContractor;
        var profile = ProfileOf(index);
        var actorSeed = index % 2 == 0 ? SeedScenarioCatalogue.AdjusterA : SeedScenarioCatalogue.AdjusterB;
        var actor = new Actor(actorSeed.Id, actorSeed.DisplayName, actorSeed.Role);

        var party = pools.ClaimantFor(market.Code, random);
        var story = pools.LossFor(line, random);
        // Reported at 12:00 UTC, 20 to 119 days ago: at that hour every market's calendar date is the UTC date or later
        // (DOM-20 compares the UTC reported date with the business today). The date of loss lies 2 to 4 days further
        // back, so it is never after the reported date whatever the market's offset.
        var reportedDaysAgo = 20 + random.Next(0, 100);
        var reportedAt = new DateTimeOffset(DateOnly.FromDateTime(now.UtcDateTime).AddDays(-reportedDaysAgo), new TimeOnly(12, 0), TimeSpan.Zero);
        var lossDaysAgo = reportedDaysAgo + 2 + random.Next(0, 3);
        var today = BusinessCalendar.Today(now, market.Defaults);

        var number = string.Create(
            CultureInfo.InvariantCulture,
            $"{market.Code}-{(line == LineOfBusiness.Motor ? "MOT" : "PRP")}-{FirstClaimSerial + index:D6}");
        var claimant = new Claimant(
            new Guid(string.Create(CultureInfo.InvariantCulture, $"5eed0009-0000-4000-8000-{index:D12}")),
            party.Name,
            party.Phone,
            party.Email,
            party.Address);
        var loss = new LossEvent(story.Description, today.AddDays(-lossDaysAgo), story.Location);
        var facts = new LodgeFacts(ClaimNumber.Normalize(number), terms.PolicyId, claimant, loss, reportedAt);
        var claim = Succeeded(Claim.Lodge(facts, terms, Context(reportedAt, market, defaults)), number);
        context.Add(claim);

        var minorUnits = defaults.Currencies.MinorUnits(claim.Currency);
        var baseReserve = excess * (2 + (index % 5));
        var events = 0;
        var tick = 0;

        CommandContext Next()
        {
            tick++;
            return Context(reportedAt + (StepSpacing * tick), market, defaults);
        }

        void Record(ClaimDomainEvent domainEvent, CommandContext ctx)
        {
            var auditEvent = AuditEventFactory.ForClaimEvent(claim, domainEvent, actor, ctx);
            unitOfWork.Add(auditEvent);
            letterWriter.Write(domainEvent, auditEvent, ctx);
            events++;
        }

        decimal reserve = baseReserve;
        if (profile != Profile.Lodged)
        {
            var ctx = Next();
            Record(Succeeded(claim.PickUp(actor, ctx), number), ctx);

            ctx = Next();
            Record(Changed(claim.SetReserve(actor, CostType.Indemnity, AmountText(reserve, minorUnits), "Initial estimate from the repairer's photos of the damage.", ctx), number), ctx);
            for (var step = 1; step <= ReserveAdjustments; step++)
            {
                reserve += excess;
                ctx = Next();
                Record(Changed(claim.SetReserve(actor, CostType.Indemnity, AmountText(reserve, minorUnits), "Reserve revised after the repairer's updated estimate.", ctx), number), ctx);
            }
        }

        if (profile is Profile.Approved or Profile.Settled)
        {
            var ctx = Next();
            Record(Succeeded(claim.Approve(actor, terms, null, ctx), number), ctx);
        }

        if (profile == Profile.Settled)
        {
            // Gross = the reserve plus the whole excess, so the net is the whole reserve (the T4.01 pattern).
            var payee = new PayeeInfo(PayeeType.Claimant, claim.Claimant.Id, claim.Market, null);
            var instruction = new PaymentInstruction(
                CostType.Indemnity,
                payee.Type,
                payee.Id,
                null,
                AmountText(reserve + excess, minorUnits),
                RetryOfPaymentNumber: null);
            var ctx = Next();
            Record(Succeeded(claim.RequestPayment(actor, instruction, payee, terms, ctx), number), ctx);

            // Stretch 2: a payment at or above the market's threshold waits for the Claims Manager before it can be sent.
            if (claim.Payments.Single(p => p.Number == 1).IsAwaitingApproval())
            {
                var manager = new Actor(SeedScenarioCatalogue.Manager.Id, SeedScenarioCatalogue.Manager.DisplayName, SeedScenarioCatalogue.Manager.Role);
                ctx = Next();
                Record(Succeeded(claim.ApprovePayment(manager, 1, ctx), number), ctx);
            }

            ctx = Next();
            var reference = referenceGenerator.NextReference(claim.Number, 1);
            Record(Changed(claim.SendPayment(actor, 1, reference, null, terms, ctx), number), ctx);
        }

        // Messages fill the claim up to about EventsPerClaim events; the close (Settled only) is the last step, so its
        // event is counted before the messages are placed.
        var closing = profile == Profile.Settled ? 1 : 0;
        var messages = Math.Max(0, EventsPerClaim - events - closing);
        for (var n = 1; n <= messages; n++)
        {
            var ctx = Next();
            var text = string.Create(CultureInfo.InvariantCulture, $"Update {n} on the repair estimate and the planned inspection date.");
            var message = Succeeded(
                n % 2 == 1
                    ? Message.CreateOutbound(claim.Id, claim.Market, repairer, text, actor, ctx)
                    : Message.LogInbound(claim.Id, claim.Market, repairer, text, actor, ctx),
                number);
            unitOfWork.Add(message);
            unitOfWork.Add(AuditEventFactory.RepairerMessage(message, actor, ctx));
        }

        if (profile == Profile.Settled)
        {
            var ctx = Next();
            Record(Succeeded(claim.Close(actor, new CloseRequest(ClosureOutcome.Settled, null, null, null, null), terms, null, ctx), number), ctx);
        }

        var outcome = await unitOfWork.SaveAsync(CancellationToken.None);
        if (outcome is not SaveOutcome.Saved)
        {
            throw new InvalidOperationException($"The stress claim {number} was not saved: {outcome}.");
        }
    }

    /// <summary>40 % Settled, then the open claims in equal parts Lodged, InAssessment and Approved.</summary>
    private static Profile ProfileOf(int index) => (index % 5) switch
    {
        0 or 1 => Profile.Settled,
        2 => Profile.Lodged,
        3 => Profile.InAssessment,
        _ => Profile.Approved,
    };

    private static CommandContext Context(DateTimeOffset at, StressMarket market, BusinessDefaultsSnapshot defaults) =>
        new(at, BusinessCalendar.Today(at, market.Defaults), defaults);

    /// <summary>An amount as the plain invariant decimal string a command takes, with exactly the currency's minor units.</summary>
    private static string AmountText(decimal amount, int minorUnits) =>
        amount.ToString("F" + minorUnits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>The value of a successful seeded command; a refusal is a programming error.</summary>
    private static T Succeeded<T>(Result<T> result, string claimNumber) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"A stress step of claim {claimNumber} was refused with {result.Error.Code}.");

    /// <summary>The event of a seeded command that may record nothing; a no-change outcome is a programming error.</summary>
    private static ClaimDomainEvent Changed(Result<ClaimDomainEvent?> result, string claimNumber) =>
        Succeeded(result, claimNumber) ?? throw new InvalidOperationException($"A stress step of claim {claimNumber} changed nothing.");

    private enum Profile
    {
        Lodged,
        InAssessment,
        Approved,
        Settled,
    }

    /// <summary>The fictional names and loss descriptions the catalogue's claims offer (drawn with the fixed random).</summary>
    private sealed class Pools
    {
        private readonly Dictionary<string, List<SeedClaimant>> claimantsByMarket;
        private readonly Dictionary<LineOfBusiness, List<(string Description, string Location)>> lossesByLine;

        public Pools(IReadOnlyList<SeedClaim> claims)
        {
            claimantsByMarket = claims
                .GroupBy(c => c.Market, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(c => c.Claimant).DistinctBy(c => c.Name).ToList(), StringComparer.Ordinal);
            lossesByLine = claims
                .GroupBy(c => c.Line)
                .ToDictionary(g => g.Key, g => g.Select(c => (c.LossDescription, c.LossLocation)).Distinct().ToList());
        }

        public SeedClaimant ClaimantFor(string market, Random random)
        {
            var pool = claimantsByMarket.GetValueOrDefault(market)
                ?? throw new InvalidOperationException($"The catalogue has no claimant for the market {market}.");
            return pool[random.Next(pool.Count)];
        }

        public (string Description, string Location) LossFor(LineOfBusiness line, Random random)
        {
            var pool = lossesByLine.GetValueOrDefault(line)
                ?? throw new InvalidOperationException($"The catalogue has no loss description for the line {line}.");
            return pool[random.Next(pool.Count)];
        }
    }

    /// <summary>One market's configured defaults, base-policy terms and repairers.</summary>
    private sealed record StressMarket(
        string Code,
        MarketDefaults Defaults,
        PolicyTerms MotorTerms,
        PolicyTerms PropertyTerms,
        decimal MotorExcess,
        decimal PropertyExcess,
        Repairer MotorRepairer,
        Repairer PropertyContractor);
}
