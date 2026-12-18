using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Support;

/// <summary>
/// Builds a <see cref="CommandContext"/> for Domain tests (T2.04; LLD-2.5 "Domain test support", A2-T2.04).
/// Defaults: <see cref="CommandContext.Now"/> = <see cref="DefaultNow"/> (a fixed UTC instant),
/// <see cref="CommandContext.Today"/> = the UTC date of <c>Now</c>, <see cref="CommandContext.Defaults"/> = a minimal
/// valid snapshot (<see cref="DefaultSnapshot"/>), no <see cref="CommandContext.Assignee"/>. Tests never read a clock.
/// </summary>
internal sealed class CommandContextBuilder
{
    /// <summary>The default request instant.</summary>
    public static readonly DateTimeOffset DefaultNow = new(2026, 2, 2, 10, 30, 0, TimeSpan.Zero);

    private DateTimeOffset now = DefaultNow;
    private DateOnly? today;
    private BusinessDefaultsSnapshot? defaults;
    private Actor? assignee;

    /// <summary>
    /// A minimal valid snapshot: GBP with 2 minor units, the UK market, reason 10–1000, message and note 1–4000,
    /// one decline reason, one document type, PDF only, 10,485,760 bytes, 3 documents per message, the Approved
    /// trigger and 30 settlement days.
    /// </summary>
    /// <returns>A new snapshot.</returns>
    /// <param name="approvalThresholds">Stretch 2: the approval thresholds, or null for none (the default).</param>
    public static BusinessDefaultsSnapshot DefaultSnapshot(IReadOnlyDictionary<Currency, Money>? approvalThresholds = null)
    {
        var uk = new MarketCode(PolicyTermsBuilder.DefaultMarket);
        var gbp = new Currency(PolicyTermsBuilder.DefaultCurrency);
        return new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { [PolicyTermsBuilder.DefaultCurrency] = 2 }),
            new Dictionary<MarketCode, MarketDefaults> { [uk] = new(uk, gbp, BusinessCalendar.UtcRule, 24, 48) },
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [new DeclineReasonDefinition("Other", new HashSet<MarketCode>(), requiresCoverageAlert: false)],
            ["Photo"],
            ["Pdf"],
            maxDocumentBytes: 10_485_760,
            maxDocumentsPerMessage: 3,
            notificationTriggers: new HashSet<string>(StringComparer.Ordinal) { "Approved" },
            inSettlementDays: 30,
            approvalThresholds: approvalThresholds);
    }

    /// <summary>Sets the request instant; <c>Today</c> follows its UTC date unless <see cref="OnBusinessDay"/> is used.</summary>
    /// <param name="value">The request instant.</param>
    /// <returns>This builder.</returns>
    public CommandContextBuilder At(DateTimeOffset value)
    {
        now = value;
        return this;
    }

    /// <summary>Sets the business today independently of the request instant.</summary>
    /// <param name="value">The business today.</param>
    /// <returns>This builder.</returns>
    public CommandContextBuilder OnBusinessDay(DateOnly value)
    {
        today = value;
        return this;
    }

    /// <summary>Sets the business defaults snapshot.</summary>
    /// <param name="value">The snapshot.</param>
    /// <returns>This builder.</returns>
    public CommandContextBuilder WithDefaults(BusinessDefaultsSnapshot value)
    {
        defaults = value;
        return this;
    }

    /// <summary>Uses the default snapshot with one approval threshold in the default currency (Stretch 2, FR-139).</summary>
    /// <param name="amount">The threshold amount.</param>
    /// <returns>This builder.</returns>
    public CommandContextBuilder WithApprovalThreshold(decimal amount)
    {
        var currency = new Currency(PolicyTermsBuilder.DefaultCurrency);
        defaults = DefaultSnapshot(new Dictionary<Currency, Money> { [currency] = new Money(amount, currency) });
        return this;
    }

    /// <summary>Sets the loaded claim's current assignee (CP-6, A2-T2.04).</summary>
    /// <param name="value">The assignee.</param>
    /// <returns>This builder.</returns>
    public CommandContextBuilder WithAssignee(Actor value)
    {
        assignee = value;
        return this;
    }

    /// <summary>Builds the context.</summary>
    /// <returns>The context.</returns>
    public CommandContext Build() =>
        new(now, today ?? DateOnly.FromDateTime(now.UtcDateTime), defaults ?? DefaultSnapshot(), assignee);
}
