using System.Linq.Expressions;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims.Flags;

/// <summary>
/// Unit tests for <see cref="FlagRules"/> (T2.12; LLD-2.8, DOM-36, DOM-101, H50, VN-02): every predicate is compiled
/// and run in memory against a fixed clock, with thresholds taken only from the snapshot. Claims and terms are
/// arranged with the Support builders; facts not held by a <see cref="Claim"/> are set on the projection record.
/// </summary>
public sealed class FlagRulesTests
{
    /// <summary>The fixed read instant: exactly 48 hours after the builder's default report instant.</summary>
    private static readonly DateTimeOffset Now = ClaimBuilder.DefaultReportedAt.AddHours(48);

    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private static readonly ClaimStatus[] OpenStatuses =
        [ClaimStatus.Lodged, ClaimStatus.InAssessment, ClaimStatus.AwaitingInformation, ClaimStatus.Approved];

    public static TheoryData<ClaimStatus> AllStatuses() => new(Enum.GetValues<ClaimStatus>());

    public static TheoryData<ClaimStatus> Open() => new(OpenStatuses);

    public static TheoryData<ClaimStatus> PastLodgedOpen() =>
        new(ClaimStatus.InAssessment, ClaimStatus.AwaitingInformation, ClaimStatus.Approved);

    public static TheoryData<NeedsAttentionFlag> Flags() => new(Enum.GetValues<NeedsAttentionFlag>());

    // ---- Context ------------------------------------------------------------------------------------------------

    [Fact]
    public void Context_takes_one_cutoff_per_snapshot_market_from_its_configured_hours()
    {
        var context = FlagEvaluationContext.Create(Now, Today, Snapshot(("UK", 48, 48), ("IE", 24, 72)));

        Assert.Equal(Today, context.Today);
        Assert.Equal(Now, context.Now);
        Assert.Equal(new[] { "IE", "UK" }, context.PickUpCutoffs.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Now.AddHours(-48), context.PickUpCutoffs["UK"]);
        Assert.Equal(Now.AddHours(-24), context.PickUpCutoffs["IE"]);
        Assert.Equal(Now.AddHours(-48), context.PaymentCutoffs["UK"]);
        Assert.Equal(Now.AddHours(-72), context.PaymentCutoffs["IE"]);
    }

    // ---- (a) FollowUpOverdue ------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Open))]
    public void FollowUpOverdue_is_on_for_yesterday_and_off_for_today_on_every_open_status(ClaimStatus status)
    {
        var rules = Rules();
        var facts = Facts(new ClaimBuilder().WithStatus(status));

        Assert.True(Run(rules.FollowUpOverdue, facts with { FollowUpDate = Today.AddDays(-1) }));
        Assert.False(Run(rules.FollowUpOverdue, facts with { FollowUpDate = Today }));
        Assert.False(Run(rules.FollowUpOverdue, facts with { FollowUpDate = Today.AddDays(1) }));
        Assert.False(Run(rules.FollowUpOverdue, facts with { FollowUpDate = null }));
    }

    [Fact]
    public void FollowUpOverdue_is_off_on_a_closed_claim()
    {
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.Closed)) with { FollowUpDate = Today.AddDays(-1) };

        Assert.False(Run(Rules().FollowUpOverdue, facts));
    }

    [Fact]
    public void FollowUpOverdue_compares_with_the_context_today_not_the_instant()
    {
        // One second before midnight UTC the business today is still the earlier date (DOM-101).
        var now = new DateTimeOffset(2026, 3, 10, 23, 59, 59, TimeSpan.Zero);
        var rules = new FlagRules(FlagEvaluationContext.Create(now, new DateOnly(2026, 3, 10), Snapshot()));
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.InAssessment));

        Assert.False(Run(rules.FollowUpOverdue, facts with { FollowUpDate = new DateOnly(2026, 3, 10) }));
        Assert.True(Run(rules.FollowUpOverdue, facts with { FollowUpDate = new DateOnly(2026, 3, 9) }));
    }

    // ---- (b) ReplyOwed ------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void ReplyOwed_follows_the_thread_fact_on_every_status_including_closed(ClaimStatus status)
    {
        var rules = Rules();
        var facts = Facts(new ClaimBuilder().WithStatus(status));

        Assert.True(Run(rules.ReplyOwed, facts with { HasThreadAwaitingReply = true }));
        Assert.False(Run(rules.ReplyOwed, facts with { HasThreadAwaitingReply = false }));
    }

    // ---- (c) PickUpOverdue --------------------------------------------------------------------------------------

    [Fact]
    public void PickUpOverdue_is_off_at_exactly_48_hours_and_on_at_48_hours_and_one_second()
    {
        var facts = Facts(new ClaimBuilder());

        Assert.False(Run(Rules(Now).PickUpOverdue, facts));
        Assert.True(Run(Rules(Now.AddSeconds(1)).PickUpOverdue, facts));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    [InlineData(ClaimStatus.Closed)]
    public void PickUpOverdue_applies_only_to_lodged_claims(ClaimStatus status)
    {
        var facts = Facts(new ClaimBuilder().WithStatus(status));

        Assert.False(Run(Rules(Now.AddHours(100)).PickUpOverdue, facts));
    }

    [Fact]
    public void PickUpOverdue_threshold_comes_only_from_the_snapshot_24_hour_override_is_on_at_25_hours()
    {
        var facts = Facts(new ClaimBuilder());
        var at25Hours = ClaimBuilder.DefaultReportedAt.AddHours(25);

        Assert.False(Run(Rules(at25Hours, Snapshot(("UK", 48, 48))).PickUpOverdue, facts));
        Assert.True(Run(Rules(at25Hours, Snapshot(("UK", 24, 48))).PickUpOverdue, facts));
    }

    [Fact]
    public void PickUpOverdue_uses_the_cutoff_of_the_claim_market()
    {
        var snapshot = Snapshot(("UK", 48, 48), ("IE", 24, 48), ("IN", 72, 48));
        var rules = Rules(ClaimBuilder.DefaultReportedAt.AddHours(25), snapshot);

        Assert.False(Run(rules.PickUpOverdue, Facts(new ClaimBuilder(Terms("UK", "GBP")))));
        Assert.True(Run(rules.PickUpOverdue, Facts(new ClaimBuilder(Terms("IE", "EUR")))));
        Assert.False(Run(rules.PickUpOverdue, Facts(new ClaimBuilder(Terms("IN", "INR")))));
    }

    [Fact]
    public void PickUpOverdue_matches_the_market_code_by_value()
    {
        var facts = Facts(new ClaimBuilder()) with { Market = new string(['U', 'K']) };

        Assert.True(Run(Rules(Now.AddSeconds(1)).PickUpOverdue, facts));
    }

    [Fact]
    public void PickUpOverdue_is_off_for_a_market_the_snapshot_does_not_hold()
    {
        var facts = Facts(new ClaimBuilder()) with { Market = "XX" };

        Assert.False(Run(Rules(Now.AddHours(1000)).PickUpOverdue, facts));
    }

    // ---- (e) CoverageAlert --------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void CoverageAlert_is_on_outside_the_cover_on_every_status_including_closed(ClaimStatus status)
    {
        var rules = Rules();
        var terms = new PolicyTermsBuilder()
            .WithCover(new DateOnly(2025, 6, 1), new DateOnly(2026, 5, 31))
            .Build();
        var builder = new ClaimBuilder(terms).WithStatus(status);

        Assert.True(Run(rules.CoverageAlert, Facts(builder.WithDateOfLoss(new DateOnly(2025, 5, 31)))));
        Assert.False(Run(rules.CoverageAlert, Facts(builder.WithDateOfLoss(new DateOnly(2025, 6, 1)))));
        Assert.False(Run(rules.CoverageAlert, Facts(builder.WithDateOfLoss(new DateOnly(2026, 5, 31)))));
        Assert.True(Run(rules.CoverageAlert, Facts(builder.WithDateOfLoss(new DateOnly(2026, 6, 1)))));
    }

    [Fact]
    public void CoverageAlert_is_on_from_the_cancellation_date_and_off_before_it()
    {
        var rules = Rules();
        var terms = new PolicyTermsBuilder().WithCancellation(new DateOnly(2026, 1, 8)).Build();

        Assert.True(Run(rules.CoverageAlert, Facts(new ClaimBuilder(terms).WithDateOfLoss(new DateOnly(2026, 1, 8)))));
        Assert.True(Run(rules.CoverageAlert, Facts(new ClaimBuilder(terms).WithDateOfLoss(new DateOnly(2026, 1, 9)))));
        Assert.False(Run(rules.CoverageAlert, Facts(new ClaimBuilder(terms).WithDateOfLoss(new DateOnly(2026, 1, 7)))));
    }

    // ---- (g) NoReserveSet ---------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(PastLodgedOpen))]
    public void NoReserveSet_is_on_past_lodged_without_an_indemnity_movement_since_the_handover(ClaimStatus status)
    {
        var rules = Rules();
        var pickedUp = ClaimBuilder.DefaultReportedAt.AddHours(1);
        var facts = Facts(new ClaimBuilder().WithStatus(status)) with { LastHandoverAt = pickedUp };

        Assert.True(Run(rules.NoReserveSet, facts with { LastIndemnityMovementAt = null }));
        Assert.True(Run(rules.NoReserveSet, facts with { LastIndemnityMovementAt = pickedUp.AddSeconds(-1) }));
        Assert.False(Run(rules.NoReserveSet, facts with { LastIndemnityMovementAt = pickedUp }));
        Assert.False(Run(rules.NoReserveSet, facts with { LastIndemnityMovementAt = pickedUp.AddMinutes(5) }));
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged)]
    [InlineData(ClaimStatus.Closed)]
    public void NoReserveSet_is_off_on_lodged_and_closed_claims(ClaimStatus status)
    {
        var facts = Facts(new ClaimBuilder().WithStatus(status)) with
        {
            LastHandoverAt = ClaimBuilder.DefaultReportedAt.AddHours(1),
            LastIndemnityMovementAt = null,
        };

        Assert.False(Run(Rules().NoReserveSet, facts));
    }

    [Fact]
    public void NoReserveSet_handover_rule_a_reopen_after_the_last_movement_turns_it_back_on()
    {
        var movement = ClaimBuilder.DefaultReportedAt.AddHours(2);
        var reopened = ClaimBuilder.DefaultReportedAt.AddHours(30);
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithReopenCount(1)) with
        {
            LastIndemnityMovementAt = movement,
            LastHandoverAt = reopened,
            IndemnityPaid = 0m,
        };

        Assert.True(Run(Rules().NoReserveSet, facts));
        Assert.False(Run(Rules().NoReserveSet, facts with { LastIndemnityMovementAt = reopened.AddMinutes(1) }));
    }

    [Fact]
    public void NoReserveSet_H50_exception_a_reopened_claim_with_indemnity_paid_above_zero_is_not_flagged()
    {
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithReopenCount(1)) with
        {
            LastIndemnityMovementAt = ClaimBuilder.DefaultReportedAt.AddHours(2),
            LastHandoverAt = ClaimBuilder.DefaultReportedAt.AddHours(30),
            IndemnityPaid = 0.01m,
        };

        Assert.False(Run(Rules().NoReserveSet, facts));
    }

    [Fact]
    public void NoReserveSet_H50_exception_needs_a_reopen_paid_indemnity_alone_does_not_clear_it()
    {
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.Approved).WithReopenCount(0)) with
        {
            LastHandoverAt = ClaimBuilder.DefaultReportedAt.AddHours(1),
            LastIndemnityMovementAt = null,
            IndemnityPaid = 500m,
        };

        Assert.True(Run(Rules().NoReserveSet, facts));
    }

    // ---- (h) NoFollowUpDate -------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(PastLodgedOpen))]
    public void NoFollowUpDate_is_on_past_lodged_without_a_date_and_off_with_one(ClaimStatus status)
    {
        var facts = Facts(new ClaimBuilder().WithStatus(status));

        Assert.True(Run(Rules().NoFollowUpDate, facts with { FollowUpDate = null }));
        Assert.False(Run(Rules().NoFollowUpDate, facts with { FollowUpDate = Today }));
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged)]
    [InlineData(ClaimStatus.Closed)]
    public void NoFollowUpDate_is_off_on_lodged_and_closed_claims(ClaimStatus status)
    {
        var facts = Facts(new ClaimBuilder().WithStatus(status)) with { FollowUpDate = null };

        Assert.False(Run(Rules().NoFollowUpDate, facts));
    }

    // ---- (i) PaymentNeedsAction ---------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Open))]
    public void PaymentNeedsAction_is_on_for_an_unretried_failed_payment_on_an_open_claim(ClaimStatus status)
    {
        var facts = Facts(new ClaimBuilder().WithStatus(status));

        Assert.True(Run(Rules().PaymentNeedsAction, facts with { HasUnretriedFailedPayment = true }));
        Assert.False(Run(Rules().PaymentNeedsAction, facts with { HasUnretriedFailedPayment = false }));
    }

    [Fact]
    public void PaymentNeedsAction_is_off_at_exactly_48_hours_and_on_at_48_hours_and_one_second()
    {
        var requestedAt = ClaimBuilder.DefaultReportedAt.AddHours(3);
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.Approved)) with { OldestRequestedPaymentAt = requestedAt };

        Assert.False(Run(Rules(requestedAt.AddHours(48)).PaymentNeedsAction, facts));
        Assert.True(Run(Rules(requestedAt.AddHours(48).AddSeconds(1)).PaymentNeedsAction, facts));
        Assert.False(Run(Rules(requestedAt.AddHours(1000)).PaymentNeedsAction, facts with { OldestRequestedPaymentAt = null }));
    }

    [Fact]
    public void PaymentNeedsAction_threshold_comes_only_from_the_snapshot()
    {
        var requestedAt = ClaimBuilder.DefaultReportedAt.AddHours(3);
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.Approved)) with { OldestRequestedPaymentAt = requestedAt };
        var at25Hours = requestedAt.AddHours(25);

        Assert.False(Run(Rules(at25Hours, Snapshot(("UK", 48, 48))).PaymentNeedsAction, facts));
        Assert.True(Run(Rules(at25Hours, Snapshot(("UK", 48, 24))).PaymentNeedsAction, facts));
    }

    [Fact]
    public void PaymentNeedsAction_is_resolved_by_closing_the_claim()
    {
        var facts = Facts(new ClaimBuilder().WithStatus(ClaimStatus.Closed)) with
        {
            HasUnretriedFailedPayment = true,
            OldestRequestedPaymentAt = ClaimBuilder.DefaultReportedAt,
        };

        Assert.False(Run(Rules(Now.AddHours(1000)).PaymentNeedsAction, facts));
    }

    // ---- IsFlagged and For --------------------------------------------------------------------------------------

    [Fact]
    public void IsFlagged_is_off_for_a_claim_with_no_flag()
    {
        var facts = Clean();
        var rules = Rules();

        Assert.All(Enum.GetValues<NeedsAttentionFlag>(), flag => Assert.False(Run(rules.For(flag), facts)));
        Assert.False(Run(rules.IsFlagged, facts));
    }

    [Theory]
    [MemberData(nameof(Flags))]
    public void IsFlagged_is_on_when_only_one_flag_is_on(NeedsAttentionFlag flag)
    {
        var rules = Rules(Now.AddSeconds(1));
        var facts = OnlyFlag(flag);

        Assert.Equal(
            [flag],
            Enum.GetValues<NeedsAttentionFlag>().Where(f => Run(rules.For(f), facts)));
        Assert.True(Run(rules.IsFlagged, facts));
    }

    [Fact]
    public void For_returns_the_property_of_each_flag()
    {
        var rules = Rules();

        Assert.Same(rules.FollowUpOverdue, rules.For(NeedsAttentionFlag.FollowUpOverdue));
        Assert.Same(rules.ReplyOwed, rules.For(NeedsAttentionFlag.ReplyOwed));
        Assert.Same(rules.PickUpOverdue, rules.For(NeedsAttentionFlag.PickUpOverdue));
        Assert.Same(rules.CoverageAlert, rules.For(NeedsAttentionFlag.CoverageAlert));
        Assert.Same(rules.NoReserveSet, rules.For(NeedsAttentionFlag.NoReserveSet));
        Assert.Same(rules.NoFollowUpDate, rules.For(NeedsAttentionFlag.NoFollowUpDate));
        Assert.Same(rules.PaymentNeedsAction, rules.For(NeedsAttentionFlag.PaymentNeedsAction));
        Assert.Throws<ArgumentOutOfRangeException>(() => rules.For((NeedsAttentionFlag)99));
    }

    [Fact]
    public void The_seven_flags_are_the_LLD_2_8_values_in_order()
    {
        Assert.Equal(
            ["FollowUpOverdue", "ReplyOwed", "PickUpOverdue", "CoverageAlert", "NoReserveSet", "NoFollowUpDate", "PaymentNeedsAction"],
            Enum.GetNames<NeedsAttentionFlag>());
    }

    [Fact]
    public void Reference_values_are_captured_not_inlined_so_the_read_side_sends_them_as_parameters()
    {
        var rules = Rules();
        var constants = new ConstantCollector();
        constants.Visit(rules.IsFlagged);

        Assert.DoesNotContain(constants.Values, v => v is DateOnly or DateTimeOffset);
    }

    // ---- Arrangement --------------------------------------------------------------------------------------------

    /// <summary>A Lodged claim under the default terms reported just now, so no flag is on (picked up = no).</summary>
    private static ClaimFlagFacts Clean() =>
        Facts(new ClaimBuilder()) with { ReportedAt = Now };

    /// <summary>Facts on which exactly <paramref name="flag"/> is on (read at <c>Now + 1 s</c>).</summary>
    private static ClaimFlagFacts OnlyFlag(NeedsAttentionFlag flag)
    {
        var handedOver = ClaimBuilder.DefaultReportedAt.AddHours(1);
        var pastLodged = Facts(new ClaimBuilder().WithStatus(ClaimStatus.InAssessment)) with
        {
            FollowUpDate = Today,
            LastHandoverAt = handedOver,
            LastIndemnityMovementAt = handedOver.AddMinutes(5),
        };

        return flag switch
        {
            NeedsAttentionFlag.FollowUpOverdue => pastLodged with { FollowUpDate = Today.AddDays(-1) },
            NeedsAttentionFlag.ReplyOwed => Clean() with { HasThreadAwaitingReply = true },
            NeedsAttentionFlag.PickUpOverdue => Facts(new ClaimBuilder()),
            NeedsAttentionFlag.CoverageAlert => Clean() with { DateOfLoss = PolicyTermsBuilder.DefaultInception.AddDays(-1) },
            NeedsAttentionFlag.NoReserveSet => pastLodged with { LastIndemnityMovementAt = null },
            NeedsAttentionFlag.NoFollowUpDate => pastLodged with { FollowUpDate = null },
            NeedsAttentionFlag.PaymentNeedsAction => pastLodged with { HasUnretriedFailedPayment = true },
            _ => throw new ArgumentOutOfRangeException(nameof(flag)),
        };
    }

    /// <summary>Projects a built claim and its terms into facts, with no thread, movement, handover or payment.</summary>
    private static ClaimFlagFacts Facts(ClaimBuilder builder)
    {
        var claim = builder.Build();
        var terms = builder.Terms;
        return new ClaimFlagFacts(
            Status: claim.Status,
            Market: claim.Market.Value,
            FollowUpDate: claim.FollowUpDate,
            ReportedAt: claim.ReportedAt,
            DateOfLoss: claim.Loss.DateOfLoss,
            InceptionDate: terms.InceptionDate,
            ExpiryDate: terms.ExpiryDate,
            CancellationDate: terms.CancellationDate,
            HasThreadAwaitingReply: false,
            LastHandoverAt: null,
            LastIndemnityMovementAt: null,
            ReopenCount: claim.ReopenCount,
            IndemnityPaid: 0m,
            HasUnretriedFailedPayment: false,
            OldestRequestedPaymentAt: null);
    }

    private static PolicyTerms Terms(string market, string currency) =>
        new PolicyTermsBuilder().WithMarket(market, currency).Build();

    private static FlagRules Rules() => Rules(Now);

    private static FlagRules Rules(DateTimeOffset now) => Rules(now, Snapshot());

    private static FlagRules Rules(DateTimeOffset now, BusinessDefaultsSnapshot snapshot) =>
        new(FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets.Values.First()), snapshot));

    private static bool Run(Expression<Func<ClaimFlagFacts, bool>> predicate, ClaimFlagFacts facts) =>
        predicate.Compile()(facts);

    /// <summary>The documented defaults: 48 h pick-up and 48 h payment in every market (DOM-36).</summary>
    private static BusinessDefaultsSnapshot Snapshot() =>
        Snapshot(("UK", 48, 48), ("IE", 48, 48), ("IN", 48, 48));

    private static BusinessDefaultsSnapshot Snapshot(params (string Code, int PickUpHours, int PaymentHours)[] markets)
    {
        var currencies = new Dictionary<string, string> { ["UK"] = "GBP", ["IE"] = "EUR", ["IN"] = "INR" };
        return new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2, ["EUR"] = 2, ["INR"] = 2 }),
            markets.ToDictionary(
                m => new MarketCode(m.Code),
                m => new MarketDefaults(new MarketCode(m.Code), new Currency(currencies[m.Code]), BusinessCalendar.UtcRule, m.PickUpHours, m.PaymentHours)),
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [],
            [],
            ["Pdf", "Jpeg", "Png"],
            10_485_760,
            5,
            new HashSet<string>(),
            10);
    }

    /// <summary>Collects every constant value of an expression tree.</summary>
    private sealed class ConstantCollector : ExpressionVisitor
    {
        public List<object?> Values { get; } = [];

        protected override Expression VisitConstant(ConstantExpression node)
        {
            Values.Add(node.Value);
            return base.VisitConstant(node);
        }
    }
}
