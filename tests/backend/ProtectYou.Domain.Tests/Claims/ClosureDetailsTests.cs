using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// The close-detail factories of <see cref="ClosureDetails"/> (T2.10; LLD-2.2, INV-15, INV-16; FR-30…FR-32,
/// AC-21.2…21.6, AC-22.1…22.4, AC-27.1). The market and alert rules of a decline reason come from configuration
/// (LLD-4 <c>DeclineReasons[]</c>), so these tests configure them through <see cref="DeclineSnapshot"/>.
/// </summary>
public sealed class ClosureDetailsTests
{
    private const string Explanation = "Wear and tear is excluded under section 4 of your policy.";
    private const string Text = "Claimant phoned to withdraw the claim";

    private static readonly MarketCode Uk = new("UK");
    private static readonly MarketCode In = new("IN");
    private static readonly LengthRule Reason = new(10, 1000);
    private static readonly Guid Self = Guid.Parse("0197a000-0000-7000-8000-00000000c001");
    private static readonly Guid OtherClaim = Guid.Parse("0197a000-0000-7000-8000-00000000c002");
    private static readonly Guid Policy = Guid.Parse("0197a000-0000-7000-8000-00000000d001");
    private static readonly Guid OtherPolicy = Guid.Parse("0197a000-0000-7000-8000-00000000d002");

    [Fact]
    public void Settled_records_only_the_outcome()
    {
        var details = ClosureDetails.CreateSettled();

        Assert.Equal(ClosureOutcome.Settled, details.Outcome);
        Assert.Null(details.DeclineReason);
        Assert.Null(details.CustomerExplanation);
        Assert.Null(details.ReasonText);
        Assert.Null(details.DuplicateOfClaimId);
    }

    [Fact]
    public void Declined_with_a_listed_reason_and_explanation_records_the_code_and_explanation()
    {
        // AC-21.1
        var result = ClosureDetails.CreateDeclined("Excluded", Explanation, alertActive: false, Uk, DeclineSnapshot());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClosureOutcome.Declined, result.Value.Outcome);
        Assert.Equal("Excluded", result.Value.DeclineReason);
        Assert.Equal(Explanation, result.Value.CustomerExplanation);
        Assert.Null(result.Value.ReasonText);
        Assert.Null(result.Value.DuplicateOfClaimId);
    }

    [Theory]
    [InlineData(null, Explanation)]
    [InlineData("", Explanation)]
    [InlineData("  ", Explanation)]
    [InlineData("Excluded", null)]
    [InlineData("Excluded", "")]
    [InlineData("Excluded", "   ")]
    [InlineData(null, null)]
    public void Declined_without_a_reason_or_explanation_is_refused_with_DECLINE_DETAILS_REQUIRED(string? reason, string? explanation)
    {
        // AC-21.2; AC-27.1: a missing decline explanation gets the AC-21.2 message, not the length one.
        var result = ClosureDetails.CreateDeclined(reason, explanation, alertActive: false, Uk, DeclineSnapshot());

        Assert.False(result.IsSuccess);
        Assert.Equal("DECLINE_DETAILS_REQUIRED", result.Error.Code);
    }

    [Theory]
    [InlineData("WearAndTear")]
    [InlineData("excluded")]
    public void Declined_with_a_reason_that_is_not_configured_is_refused_with_DECLINE_DETAILS_REQUIRED(string reason)
    {
        // INV-15: a listed reason (codes compared ordinally).
        var result = ClosureDetails.CreateDeclined(reason, Explanation, alertActive: false, Uk, DeclineSnapshot());

        Assert.Equal("DECLINE_DETAILS_REQUIRED", result.Error.Code);
    }

    [Fact]
    public void InformationNotProvided_on_an_IN_claim_is_refused_with_DECLINE_REASON_NOT_ALLOWED_IN_MARKET()
    {
        // AC-21.5, EC-19, H42 (configuration: InformationNotProvided excludes IN).
        var result = ClosureDetails.CreateDeclined("InformationNotProvided", Explanation, alertActive: true, In, DeclineSnapshot());

        Assert.Equal("DECLINE_REASON_NOT_ALLOWED_IN_MARKET", result.Error.Code);
    }

    [Fact]
    public void InformationNotProvided_on_a_UK_claim_is_accepted()
    {
        // AC-21.6
        var result = ClosureDetails.CreateDeclined("InformationNotProvided", Explanation, alertActive: false, Uk, DeclineSnapshot());

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void The_market_exclusion_comes_from_configuration_not_from_code()
    {
        // Without the IN exclusion configured, the same reason is accepted on IN.
        var snapshot = DeclineSnapshot(new DeclineReasonDefinition("InformationNotProvided", new HashSet<MarketCode>(), false));

        var result = ClosureDetails.CreateDeclined("InformationNotProvided", Explanation, alertActive: false, In, snapshot);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void OutsidePolicyPeriod_without_an_active_alert_is_refused_with_OUTSIDE_POLICY_PERIOD_NOT_ALLOWED()
    {
        // AC-21.3, EC-18
        var result = ClosureDetails.CreateDeclined("OutsidePolicyPeriod", Explanation, alertActive: false, Uk, DeclineSnapshot());

        Assert.Equal("OUTSIDE_POLICY_PERIOD_NOT_ALLOWED", result.Error.Code);
    }

    [Fact]
    public void OutsidePolicyPeriod_with_an_active_alert_is_accepted()
    {
        // AC-21.4
        var result = ClosureDetails.CreateDeclined("OutsidePolicyPeriod", Explanation, alertActive: true, Uk, DeclineSnapshot());

        Assert.True(result.IsSuccess);
        Assert.Equal("OutsidePolicyPeriod", result.Value.DeclineReason);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(1001)]
    public void Declined_explanation_outside_10_to_1000_is_refused_with_REASON_LENGTH_INVALID_naming_customerExplanation(int length)
    {
        // AC-27.1
        var result = ClosureDetails.CreateDeclined("Excluded", new string('x', length), alertActive: false, Uk, DeclineSnapshot());

        Assert.Equal("REASON_LENGTH_INVALID", result.Error.Code);
        Assert.Equal("customerExplanation", result.Error.Details["field"]);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public void Declined_explanation_of_exactly_10_or_1000_is_accepted(int length)
    {
        var result = ClosureDetails.CreateDeclined("Excluded", new string('x', length), alertActive: false, Uk, DeclineSnapshot());

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Declined_checks_details_then_market_then_alert_then_length()
    {
        var snapshot = DeclineSnapshot(new DeclineReasonDefinition("Both", new HashSet<MarketCode> { In }, true));

        Assert.Equal("DECLINE_DETAILS_REQUIRED", ClosureDetails.CreateDeclined("Both", null, false, In, snapshot).Error.Code);
        Assert.Equal("DECLINE_REASON_NOT_ALLOWED_IN_MARKET", ClosureDetails.CreateDeclined("Both", "short", false, In, snapshot).Error.Code);
        Assert.Equal("OUTSIDE_POLICY_PERIOD_NOT_ALLOWED", ClosureDetails.CreateDeclined("Both", "short", false, Uk, snapshot).Error.Code);
        Assert.Equal("REASON_LENGTH_INVALID", ClosureDetails.CreateDeclined("Both", "short", true, Uk, snapshot).Error.Code);
    }

    [Fact]
    public void Withdrawn_with_text_records_the_text()
    {
        // AC-22.1
        var result = ClosureDetails.CreateWithdrawn(Text, Reason);

        Assert.True(result.IsSuccess);
        Assert.Equal(ClosureOutcome.Withdrawn, result.Value.Outcome);
        Assert.Equal(Text, result.Value.ReasonText);
        Assert.Null(result.Value.DeclineReason);
        Assert.Null(result.Value.DuplicateOfClaimId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(9)]
    [InlineData(1001)]
    public void Withdrawn_text_missing_or_outside_10_to_1000_is_refused_with_REASON_LENGTH_INVALID_naming_text(int? length)
    {
        // AC-27.1
        var result = ClosureDetails.CreateWithdrawn(length is null ? null : new string('x', length.Value), Reason);

        Assert.Equal("REASON_LENGTH_INVALID", result.Error.Code);
        Assert.Equal("text", result.Error.Details["field"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ClosureOutcome.Settled)]
    [InlineData(ClosureOutcome.Declined)]
    [InlineData(ClosureOutcome.Withdrawn)]
    public void Duplicate_of_another_claim_on_the_same_policy_not_closed_as_Duplicate_records_the_original(ClosureOutcome? outcome)
    {
        // AC-22.2, AC-22.4: an open original, or one closed with another outcome, is valid.
        var original = Candidate(OtherClaim, Policy, outcome);

        var result = ClosureDetails.CreateDuplicate(original, Self, Policy, "Same collision reported twice", Reason);

        Assert.True(result.IsSuccess);
        Assert.Equal(ClosureOutcome.Duplicate, result.Value.Outcome);
        Assert.Equal(OtherClaim, result.Value.DuplicateOfClaimId);
        Assert.Equal("Same collision reported twice", result.Value.ReasonText);
        Assert.Null(result.Value.DeclineReason);
    }

    public static TheoryData<string> InvalidOriginals => ["missing", "self", "other policy", "duplicate"];

    [Theory]
    [MemberData(nameof(InvalidOriginals))]
    public void Duplicate_original_missing_self_on_another_policy_or_itself_a_Duplicate_is_refused(string kind)
    {
        // AC-22.3, EC-23
        var original = kind switch
        {
            "missing" => null,
            "self" => Candidate(Self, Policy, null),
            "other policy" => Candidate(OtherClaim, OtherPolicy, null),
            _ => Candidate(OtherClaim, Policy, ClosureOutcome.Duplicate),
        };

        var result = ClosureDetails.CreateDuplicate(original, Self, Policy, Text, Reason);

        Assert.Equal("DUPLICATE_ORIGINAL_INVALID", result.Error.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(9)]
    [InlineData(1001)]
    public void Duplicate_text_is_checked_before_the_original(int? length)
    {
        // AC-27.1; LLD-2.5 step 5: text length before the duplicate original.
        var result = ClosureDetails.CreateDuplicate(null, Self, Policy, length is null ? null : new string('x', length.Value), Reason);

        Assert.Equal("REASON_LENGTH_INVALID", result.Error.Code);
        Assert.Equal("text", result.Error.Details["field"]);
    }

    [Fact]
    public void Null_rule_market_or_snapshot_throws()
    {
        Assert.Throws<ArgumentNullException>(() => ClosureDetails.CreateWithdrawn(Text, null!));
        Assert.Throws<ArgumentNullException>(() => ClosureDetails.CreateDuplicate(null, Self, Policy, Text, null!));
        Assert.Throws<ArgumentNullException>(() => ClosureDetails.CreateDeclined("Excluded", Explanation, false, null!, DeclineSnapshot()));
        Assert.Throws<ArgumentNullException>(() => ClosureDetails.CreateDeclined("Excluded", Explanation, false, Uk, null!));
    }

    /// <summary>
    /// The default test snapshot with the six MVP decline reasons (LLD-2.2 enumeration): <c>OutsidePolicyPeriod</c>
    /// requires the alert and <c>InformationNotProvided</c> excludes IN (H42), or the given reasons instead.
    /// </summary>
    internal static BusinessDefaultsSnapshot DeclineSnapshot(params DeclineReasonDefinition[] reasons)
    {
        var d = CommandContextBuilder.DefaultSnapshot();
        var none = new HashSet<MarketCode>();
        DeclineReasonDefinition[] mvp =
        [
            new("NotCovered", none, false),
            new("OutsidePolicyPeriod", none, true),
            new("Excluded", none, false),
            new("BelowExcess", none, false),
            new("InformationNotProvided", new HashSet<MarketCode> { In }, false),
            new("Other", none, false),
        ];
        return new BusinessDefaultsSnapshot(
            d.Currencies,
            d.Markets,
            d.Reason,
            d.MessageText,
            d.NoteText,
            reasons.Length == 0 ? mvp : reasons,
            d.DocumentTypes,
            d.AllowedFileKinds,
            d.MaxDocumentBytes,
            d.MaxDocumentsPerMessage,
            d.NotificationTriggers,
            d.InSettlementDays);
    }

    private static DuplicateCandidate Candidate(Guid id, Guid policyId, ClosureOutcome? outcome) =>
        new(id, policyId, outcome, ClaimNumber.Normalize("UK-MOT-000123"));
}
