using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Claims.Flags;

/// <summary>
/// Unit tests for <see cref="SurveyorAdvisoryRule"/> (TS4.01; LLD-2.8 S4 row, DOM-102, FR-144, AC-69.1…69.6): the
/// predicate runs in memory against hand-built facts with the configured threshold of INR 50,000.00.
/// </summary>
public sealed class SurveyorAdvisoryTests
{
    private static readonly Money Threshold = new(50_000m, new Currency("INR"));

    private static readonly SurveyorAdvisoryRule Rule = new(Threshold);

    public static TheoryData<ClaimStatus> OpenStatuses() =>
        new(ClaimStatus.Lodged, ClaimStatus.InAssessment, ClaimStatus.AwaitingInformation, ClaimStatus.Approved);

    [Fact]
    public void Reserve_plus_excess_above_the_threshold_advises_a_surveyor()
    {
        Assert.True(Rule.Applies(Facts(46_000m, 5_000m)));
    }

    [Fact]
    public void Reserve_plus_excess_exactly_at_the_threshold_does_not_advise()
    {
        Assert.False(Rule.Applies(Facts(45_000m, 5_000m)));
    }

    [Fact]
    public void The_loaded_claim_overload_agrees_with_the_facts_predicate()
    {
        var inr = new Currency("INR");
        Assert.True(Rule.Applies(ClaimStatus.Approved, new MarketCode("IN"), LineOfBusiness.Motor, new Money(46_000m, inr), new Money(5_000m, inr)));
        Assert.False(Rule.Applies(ClaimStatus.Approved, new MarketCode("IN"), LineOfBusiness.Motor, new Money(45_000m, inr), new Money(5_000m, inr)));
        Assert.False(Rule.Applies(ClaimStatus.Closed, new MarketCode("IN"), LineOfBusiness.Motor, new Money(46_000m, inr), new Money(5_000m, inr)));
    }

    [Fact]
    public void One_paisa_above_the_threshold_advises()
    {
        Assert.True(Rule.Applies(Facts(45_000.01m, 5_000m)));
    }

    [Theory]
    [MemberData(nameof(OpenStatuses))]
    public void Every_open_status_can_be_advised(ClaimStatus status)
    {
        Assert.True(Rule.Applies(Facts(46_000m, 5_000m) with { Status = status }));
    }

    [Fact]
    public void A_closed_claim_is_never_advised()
    {
        Assert.False(Rule.Applies(Facts(46_000m, 5_000m) with { Status = ClaimStatus.Closed }));
    }

    [Fact]
    public void Only_the_India_market_is_advised()
    {
        Assert.False(Rule.Applies(Facts(46_000m, 5_000m) with { Market = "UK" }));
    }

    [Fact]
    public void Only_a_motor_policy_is_advised()
    {
        Assert.False(Rule.Applies(Facts(46_000m, 5_000m) with { Line = LineOfBusiness.Property }));
    }

    [Fact]
    public void The_threshold_comes_from_the_rule_not_from_the_code()
    {
        var lower = new SurveyorAdvisoryRule(new Money(40_000m, new Currency("INR")));
        Assert.True(lower.Applies(Facts(45_000m, 5_000m)));
        Assert.False(Rule.Applies(Facts(45_000m, 5_000m)));
    }

    [Fact]
    public void The_advisory_is_not_part_of_the_flag_set()
    {
        // AC-69.6: an advised claim with no other issue is not flagged, and the flag enum has no advisory member.
        var advised = Facts(46_000m, 5_000m);
        Assert.True(Rule.Applies(advised));
        Assert.DoesNotContain(Enum.GetNames<NeedsAttentionFlag>(), n => n.Contains("Surveyor", StringComparison.Ordinal));
    }

    private static ClaimFlagFacts Facts(decimal indemnityReserve, decimal policyExcess) =>
        new(
            Status: ClaimStatus.Approved,
            Market: "IN",
            FollowUpDate: null,
            ReportedAt: new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
            DateOfLoss: new DateOnly(2026, 11, 28),
            InceptionDate: new DateOnly(2026, 1, 1),
            ExpiryDate: new DateOnly(2026, 12, 31),
            CancellationDate: null,
            HasThreadAwaitingReply: false,
            LastHandoverAt: null,
            LastIndemnityMovementAt: null,
            ReopenCount: 0,
            IndemnityPaid: 0m,
            HasUnretriedFailedPayment: false,
            OldestRequestedPaymentAt: null,
            IndemnityReserve: indemnityReserve,
            PolicyExcess: policyExcess,
            Line: LineOfBusiness.Motor);
}
