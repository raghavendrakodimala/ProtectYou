using System.Reflection;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Audit;

/// <summary>
/// Unit tests for <see cref="AuditSummaryBuilder"/> and <see cref="AuditFields"/> (T2.14; LLD-2.10 "Summary tokens",
/// R7.3-1, R7.3-2, R7.4-1, R7.5-1; INV-41, LD-12, DOM-45, FR-112): typed inputs only, the closed token list, Changes
/// only from Status/Assignee/Money/Date, Facts only from Code, invariant stored values, and one summary per MVP
/// event type as LLD-2.10 lists it.
/// </summary>
public sealed class AuditSummaryBuilderTests
{
    private static readonly Currency Gbp = new("GBP");
    private static readonly Currency Inr = new("INR");
    private static readonly Currency Jpy = new("JPY");
    private static readonly Currency Kwd = new("KWD");

    private static readonly CurrencyTable Table = new(new Dictionary<string, int>
    {
        ["GBP"] = 2,
        ["INR"] = 2,
        ["JPY"] = 0,
        ["KWD"] = 3,
    });

    private static readonly Guid StaffA = Guid.Parse("0197a000-0000-7000-8000-000000000001");
    private static readonly Guid StaffB = Guid.Parse("0197a000-0000-7000-8000-000000000002");
    private static readonly Guid Repairer = Guid.Parse("0197a000-0000-7000-8000-000000000003");
    private static readonly Guid DocumentA = Guid.Parse("0197a000-0000-7000-8000-000000000004");
    private static readonly Guid DocumentB = Guid.Parse("0197a000-0000-7000-8000-000000000005");
    private static readonly Guid Movement = Guid.Parse("0197a000-0000-7000-8000-000000000006");

    /// <summary>The Stretch 2 tokens of LLD-2.10 "Summary tokens".</summary>
    private static readonly string[] S2Tokens = ["threshold", "amountAtDecision", "requiresApproval", "trigger", "approver"];

    /// <summary>The MVP tokens of LLD-2.10 "Summary tokens" (S2 tokens excluded, LD-18), with release parts.</summary>
    private static readonly string[] MvpFixedTokens =
    [
        "status", "assignee", "followUpDate", "total", "delta", "gross", "excess", "net",
        "coverageAlert", "outcome", "previousOutcome", "costType", "reserveMovementKind", "payeeType", "paymentStatus",
        "triggerEventType", "letterTemplateKey", "recipientType", "declineReason", "documentType", "failureReason",
        "originalClaimNumber", "duplicateClaimNumber", "paymentNumber", "retryOfNumber", "reference", "reopenCount",
        "sizeBytes", "repairerId", "attachmentDocumentIds",
    ];

    private static AuditSummaryBuilder NewBuilder() => new(Table);

    private static AuditChange SingleChange(AuditSummary summary) => Assert.Single(summary.Changes);

    // AuditFields: the closed list.

    [Fact]
    public void AuditFields_holds_exactly_the_MVP_tokens_of_LLD_2_10()
    {
        var tokens = typeof(AuditFields)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && !f.Name.StartsWith("ReleasePart", StringComparison.Ordinal))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal);

        Assert.Equal(MvpFixedTokens.Concat(S2Tokens).Order(StringComparer.Ordinal), tokens);
    }

    [Fact]
    public void AuditFields_holds_the_S2_tokens_and_no_other_stretch_token()
    {
        var values = typeof(AuditFields)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var s2 in S2Tokens)
        {
            Assert.Contains(s2, values);
        }
    }

    [Theory]
    [InlineData(1, "amount", "release.1.amount")]
    [InlineData(2, "costType", "release.2.costType")]
    [InlineData(12, "movementId", "release.12.movementId")]
    public void Release_builds_the_release_token(int n, string part, string expected)
    {
        Assert.Equal(expected, AuditFields.Release(n, part));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Release_rejects_a_position_below_one(int n)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditFields.Release(n, AuditFields.ReleasePartAmount));
    }

    [Theory]
    [InlineData("total")]
    [InlineData("Amount")]
    [InlineData("")]
    public void Release_rejects_an_unknown_part(string part)
    {
        Assert.Throws<ArgumentException>(() => AuditFields.Release(1, part));
    }

    // Changes.

    [Fact]
    public void Status_stores_enum_names_as_a_change()
    {
        var change = SingleChange(NewBuilder().Status(ClaimStatus.Lodged, ClaimStatus.InAssessment).Build());

        Assert.Equal(("status", "Lodged", "InAssessment"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public void Status_rejects_an_undefined_value()
    {
        var builder = NewBuilder();

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Status((ClaimStatus)99, ClaimStatus.Closed));
        builder.Status(ClaimStatus.Approved, ClaimStatus.Closed);
        Assert.Single(builder.Build().Changes);
    }

    [Fact]
    public void Assignee_stores_staff_ids_in_D_format()
    {
        var change = SingleChange(NewBuilder().Assignee(StaffA, StaffB).Build());

        Assert.Equal(("assignee", StaffA.ToString("D"), StaffB.ToString("D")), (change.Field, change.Before, change.After));
    }

    [Fact]
    public void Assignee_stores_null_before_when_unassigned()
    {
        var change = SingleChange(NewBuilder().Assignee(null, StaffA).Build());

        Assert.Null(change.Before);
        Assert.Equal(StaffA.ToString("D"), change.After);
    }

    [Theory]
    [InlineData("GBP", 1200, "GBP 1200.00")]
    [InlineData("GBP", 1250.5, "GBP 1250.50")]
    [InlineData("INR", 125000, "INR 125000.00")]
    [InlineData("JPY", 5000, "JPY 5000")]
    [InlineData("KWD", 12.5, "KWD 12.500")]
    [InlineData("GBP", 0, "GBP 0.00")]
    [InlineData("GBP", -50, "GBP -50.00")]
    public void Money_stores_ISO_code_and_amount_with_the_currency_minor_units_and_no_grouping(string code, double amount, string expected)
    {
        var money = new Money((decimal)amount, new Currency(code));

        var change = SingleChange(NewBuilder().Money(AuditFields.Delta, null, money).Build());

        Assert.Equal("delta", change.Field);
        Assert.Null(change.Before);
        Assert.Equal(expected, change.After);
    }

    [Fact]
    public void Money_stores_before_and_after()
    {
        var change = SingleChange(NewBuilder().Money(AuditFields.Total, new Money(1000m, Gbp), new Money(1500m, Gbp)).Build());

        Assert.Equal(("total", "GBP 1000.00", "GBP 1500.00"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public void Money_rejects_amounts_in_different_currencies()
    {
        Assert.Throws<InvalidOperationException>(() =>
            NewBuilder().Money(AuditFields.Total, new Money(1m, Gbp), new Money(1m, Inr)));
    }

    [Fact]
    public void Money_rejects_more_decimals_than_the_currency_minor_units()
    {
        Assert.Throws<InvalidOperationException>(() => NewBuilder().Money(AuditFields.Gross, null, new Money(1.5m, Jpy)));
        Assert.Throws<InvalidOperationException>(() => NewBuilder().Money(AuditFields.Gross, null, new Money(1.001m, Gbp)));
    }

    [Fact]
    public void Money_rejects_a_currency_not_in_the_table()
    {
        Assert.Throws<InvalidOperationException>(() => NewBuilder().Money(AuditFields.Gross, null, new Money(1m, new Currency("USD"))));
    }

    [Fact]
    public void Money_release_amount_stores_null_before_and_the_positive_amount_released()
    {
        var token = AuditFields.Release(1, AuditFields.ReleasePartAmount);

        var change = SingleChange(NewBuilder().Money(token, null, new Money(300m, Kwd)).Build());

        Assert.Equal(("release.1.amount", (string?)null, "KWD 300.000"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public void Money_release_amount_rejects_a_previous_amount()
    {
        var token = AuditFields.Release(1, AuditFields.ReleasePartAmount);

        Assert.Throws<ArgumentException>(() => NewBuilder().Money(token, new Money(1m, Gbp), new Money(300m, Gbp)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-300)]
    public void Money_release_amount_rejects_an_amount_that_is_not_positive(int amount)
    {
        var token = AuditFields.Release(2, AuditFields.ReleasePartAmount);

        Assert.Throws<ArgumentException>(() => NewBuilder().Money(token, null, new Money(amount, Gbp)));
    }

    [Fact]
    public void Date_stores_yyyy_MM_dd()
    {
        var change = SingleChange(NewBuilder().Date(AuditFields.FollowUpDate, new DateOnly(2026, 1, 5), new DateOnly(2026, 12, 31)).Build());

        Assert.Equal(("followUpDate", "2026-01-05", "2026-12-31"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public void Date_stores_null_after_when_cleared()
    {
        var change = SingleChange(NewBuilder().Date(AuditFields.FollowUpDate, new DateOnly(2026, 1, 5), null).Build());

        Assert.Equal("2026-01-05", change.Before);
        Assert.Null(change.After);
    }

    [Fact]
    public void Date_rejects_both_dates_null()
    {
        Assert.Throws<ArgumentException>(() => NewBuilder().Date(AuditFields.FollowUpDate, null, null));
    }

    // Facts.

    [Fact]
    public void Code_writes_only_facts_never_changes()
    {
        var summary = NewBuilder()
            .Code(AuditFields.DeclineReason, "NotCovered")
            .Code(AuditFields.Outcome, ClosureOutcome.Declined)
            .Code(AuditFields.CoverageAlert, true)
            .Code(AuditFields.ReopenCount, 2)
            .Code(AuditFields.SizeBytes, 5_000_000_000L)
            .Code(AuditFields.RepairerId, Repairer)
            .Code(AuditFields.AttachmentDocumentIds, [DocumentA, DocumentB])
            .Build();

        Assert.Empty(summary.Changes);
        Assert.Equal("NotCovered", summary.Facts["declineReason"]);
        Assert.Equal("Declined", summary.Facts["outcome"]);
        Assert.Equal("true", summary.Facts["coverageAlert"]);
        Assert.Equal("2", summary.Facts["reopenCount"]);
        Assert.Equal("5000000000", summary.Facts["sizeBytes"]);
        Assert.Equal(Repairer.ToString("D"), summary.Facts["repairerId"]);
        Assert.Equal($"{DocumentA:D},{DocumentB:D}", summary.Facts["attachmentDocumentIds"]);
    }

    [Fact]
    public void Code_stores_false_in_lower_case()
    {
        Assert.Equal("false", NewBuilder().Code(AuditFields.CoverageAlert, false).Build().Facts["coverageAlert"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("John Smith")]
    [InlineData("Damage to the rear bumper")]
    [InlineData("line\nbreak")]
    [InlineData("tab\there")]
    [InlineData(" Padded")]
    public void Code_rejects_free_text(string text)
    {
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(AuditFields.Reference, text));
    }

    [Fact]
    public void Code_rejects_an_empty_id_list_and_stores_nothing()
    {
        var builder = NewBuilder();

        Assert.Throws<ArgumentException>(() => builder.Code(AuditFields.AttachmentDocumentIds, Array.Empty<Guid>()));
        Assert.Empty(builder.Build().Facts);
        builder.Code(AuditFields.AttachmentDocumentIds, [DocumentA]);
        Assert.Equal(DocumentA.ToString("D"), builder.Build().Facts["attachmentDocumentIds"]);
    }

    [Fact]
    public void Code_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => NewBuilder().Code(AuditFields.Reference, (string)null!));
    }

    [Fact]
    public void Code_rejects_an_undefined_enum_value()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NewBuilder().Code(AuditFields.Outcome, (ClosureOutcome)42));
    }

    [Fact]
    public void Code_rejects_a_negative_count()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NewBuilder().Code(AuditFields.ReopenCount, -1));
    }

    // Closed token list and kinds (INV-41).

    [Theory]
    [InlineData("claimantName")]
    [InlineData("email")]
    [InlineData("Status")]
    [InlineData("status ")]
    [InlineData("emailSubject")]
    [InlineData("release.0.amount")]
    [InlineData("release.01.amount")]
    [InlineData("release.1.reason")]
    [InlineData("release.1")]
    [InlineData("release.x.amount")]
    [InlineData("release.99999999999.amount")]
    [InlineData("")]
    public void Every_method_rejects_a_token_outside_the_closed_list(string token)
    {
        Assert.Throws<ArgumentException>(() => NewBuilder().Money(token, null, new Money(1m, Gbp)));
        Assert.Throws<ArgumentException>(() => NewBuilder().Date(token, null, new DateOnly(2026, 1, 1)));
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(token, "Code"));
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(token, true));
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(token, 1));
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(token, Guid.Empty));
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(token, ClaimStatus.Closed));
    }

    [Theory]
    [InlineData("status")]
    [InlineData("assignee")]
    [InlineData("followUpDate")]
    [InlineData("gross")]
    [InlineData("release.1.amount")]
    public void Code_rejects_a_change_token(string token)
    {
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(token, "Value"));
    }

    [Theory]
    [InlineData("status")]
    [InlineData("followUpDate")]
    [InlineData("costType")]
    [InlineData("release.1.costType")]
    public void Money_rejects_a_token_of_another_kind(string token)
    {
        Assert.Throws<ArgumentException>(() => NewBuilder().Money(token, null, new Money(1m, Gbp)));
    }

    [Theory]
    [InlineData("status")]
    [InlineData("net")]
    [InlineData("reopenCount")]
    public void Date_rejects_a_token_of_another_kind(string token)
    {
        Assert.Throws<ArgumentException>(() => NewBuilder().Date(token, null, new DateOnly(2026, 1, 1)));
    }

    [Fact]
    public void Every_MVP_token_is_accepted_by_the_method_of_its_kind()
    {
        var builder = NewBuilder()
            .Status(ClaimStatus.Lodged, ClaimStatus.InAssessment)
            .Assignee(null, StaffA)
            .Date(AuditFields.FollowUpDate, null, new DateOnly(2026, 2, 1));
        foreach (var money in new[] { "total", "delta", "gross", "excess", "net" })
        {
            builder.Money(money, null, new Money(1m, Gbp));
        }

        var changeTokens = new HashSet<string>(["status", "assignee", "followUpDate", "total", "delta", "gross", "excess", "net"]);
        foreach (var fact in MvpFixedTokens.Where(t => !changeTokens.Contains(t)))
        {
            builder.Code(fact, "Code1");
        }

        var summary = builder.Build();
        Assert.Equal(8, summary.Changes.Count);
        Assert.Equal(MvpFixedTokens.Length - 8, summary.Facts.Count);
    }

    [Fact]
    public void A_token_is_written_at_most_once()
    {
        Assert.Throws<ArgumentException>(() => NewBuilder().Status(ClaimStatus.Lodged, ClaimStatus.InAssessment).Status(ClaimStatus.InAssessment, ClaimStatus.Approved));
        Assert.Throws<ArgumentException>(() => NewBuilder().Money(AuditFields.Net, null, new Money(1m, Gbp)).Money(AuditFields.Net, null, new Money(2m, Gbp)));
        Assert.Throws<ArgumentException>(() => NewBuilder().Code(AuditFields.PaymentNumber, "P1").Code(AuditFields.PaymentNumber, "P2"));
    }

    // Typed inputs only.

    [Fact]
    public void Builder_takes_typed_inputs_only_and_its_one_string_value_is_a_checked_code()
    {
        var methods = typeof(AuditSummaryBuilder)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => $"{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})")
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            new[]
            {
                "Assignee(Nullable`1, Guid)",
                "Build()",
                "Code(String, Boolean)",
                "Code(String, Guid)",
                "Code(String, Int32)",
                "Code(String, Int64)",
                "Code(String, IReadOnlyCollection`1)",
                "Code(String, String)",
                "Code(String, TEnum)",
                "Date(String, Nullable`1, Nullable`1)",
                "Money(String, Money, Money)",
                "Status(ClaimStatus, ClaimStatus)",
            }.Order(StringComparer.Ordinal),
            methods);
    }

    [Fact]
    public void Build_keeps_change_order_and_snapshots_the_state()
    {
        var builder = NewBuilder().Status(ClaimStatus.Approved, ClaimStatus.Closed);
        var first = builder.Build();

        builder.Date(AuditFields.FollowUpDate, new DateOnly(2026, 3, 1), null).Code(AuditFields.Outcome, ClosureOutcome.Settled);
        var second = builder.Build();

        Assert.Single(first.Changes);
        Assert.Empty(first.Facts);
        Assert.Equal(["status", "followUpDate"], second.Changes.Select(c => c.Field));
        Assert.Single(second.Facts);
    }

    [Fact]
    public void Constructor_rejects_a_null_currency_table()
    {
        Assert.Throws<ArgumentNullException>(() => new AuditSummaryBuilder(null!));
    }

    // One summary per MVP event type (LLD-2.10 table).

    public static TheoryData<AuditEventType, string[], string[]> SummariesByEventType() => new()
    {
        { AuditEventType.PickedUp, ["status", "assignee"], [] },
        { AuditEventType.InformationRequested, ["status", "followUpDate"], [] },
        { AuditEventType.InformationReceived, ["status"], [] },
        { AuditEventType.Approved, ["status"], ["coverageAlert"] },
        { AuditEventType.BackToAssessment, ["status"], [] },
        {
            AuditEventType.Closed,
            ["status", "release.1.amount", "release.2.amount", "followUpDate", "assignee"],
            ["outcome", "declineReason", "originalClaimNumber", "release.1.costType", "release.1.movementId", "release.2.costType", "release.2.movementId"]
        },
        { AuditEventType.DuplicateRecorded, [], ["duplicateClaimNumber"] },
        { AuditEventType.Reopened, ["status", "assignee"], ["previousOutcome", "reopenCount"] },
        { AuditEventType.TakenOver, ["assignee"], [] },
        { AuditEventType.FollowUpDateSet, ["followUpDate"], [] },
        { AuditEventType.ReserveSet, ["total", "delta"], ["costType", "reserveMovementKind"] },
        { AuditEventType.PaymentRequested, ["gross", "excess", "net"], ["paymentNumber", "costType", "payeeType", "retryOfNumber"] },
        { AuditEventType.PaymentSent, ["net"], ["paymentNumber", "paymentStatus", "reference"] },
        { AuditEventType.PaymentFailed, [], ["paymentNumber", "paymentStatus", "failureReason"] },
        { AuditEventType.PaymentCancelled, [], ["paymentNumber", "paymentStatus"] },
        { AuditEventType.PaymentAuthorised, ["threshold", "amountAtDecision"], ["paymentNumber", "paymentStatus", "approver"] },
        { AuditEventType.PaymentRejected, ["threshold", "amountAtDecision"], ["paymentNumber", "paymentStatus", "approver"] },
        { AuditEventType.FileNoteAdded, [], [] },
        { AuditEventType.RepairerMessageSent, [], ["repairerId", "attachmentDocumentIds"] },
        { AuditEventType.RepairerReplyLogged, [], ["repairerId", "attachmentDocumentIds"] },
        { AuditEventType.DocumentAttached, [], ["documentType", "sizeBytes"] },
        { AuditEventType.NotificationFailed, [], ["triggerEventType", "letterTemplateKey", "recipientType"] },
        { AuditEventType.ClaimantEmailSent, [], [] },
    };

    [Theory]
    [MemberData(nameof(SummariesByEventType))]
    public void Summary_per_event_type_matches_LLD_2_10(AuditEventType type, string[] changes, string[] facts)
    {
        var summary = BuildExample(type);

        Assert.Equal(changes, summary.Changes.Select(c => c.Field));
        Assert.Equal(facts.Order(StringComparer.Ordinal), summary.Facts.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_MVP_event_type_has_an_example()
    {
        var covered = SummariesByEventType().Select(row => row.Data.Item1);

        Assert.Equal(Enum.GetValues<AuditEventType>().Order(), covered.Order());
    }

    [Fact]
    public void NotificationFailed_without_drafts_has_only_the_trigger_event_type()
    {
        var summary = NewBuilder().Code(AuditFields.TriggerEventType, AuditEventType.PaymentSent).Build();

        Assert.Empty(summary.Changes);
        Assert.Equal("PaymentSent", Assert.Single(summary.Facts).Value);
    }

    [Fact]
    public void NotificationFailed_with_a_draft_stores_enum_names_R7_4_1()
    {
        var facts = BuildExample(AuditEventType.NotificationFailed).Facts;

        Assert.Equal("PaymentSent", facts["triggerEventType"]);
        Assert.Equal("PaymentAdviceRepairer", facts["letterTemplateKey"]);
        Assert.Equal("Repairer", facts["recipientType"]);
    }

    [Fact]
    public void Closed_example_stores_releases_per_R7_5_1_and_clears_the_follow_up()
    {
        var summary = BuildExample(AuditEventType.Closed);

        var release = summary.Changes.Single(c => c.Field == "release.2.amount");
        Assert.Null(release.Before);
        Assert.Equal("GBP 75.25", release.After);
        Assert.Null(summary.Changes.Single(c => c.Field == "followUpDate").After);
        Assert.Equal("Expense", summary.Facts["release.2.costType"]);
        Assert.Equal(Movement.ToString("D"), summary.Facts["release.1.movementId"]);
    }

    private static AuditSummary BuildExample(AuditEventType type)
    {
        var b = NewBuilder();
        switch (type)
        {
            case AuditEventType.PickedUp:
                b.Status(ClaimStatus.Lodged, ClaimStatus.InAssessment).Assignee(null, StaffA);
                break;
            case AuditEventType.InformationRequested:
                b.Status(ClaimStatus.InAssessment, ClaimStatus.AwaitingInformation)
                    .Date(AuditFields.FollowUpDate, null, new DateOnly(2026, 12, 23));
                break;
            case AuditEventType.InformationReceived:
                b.Status(ClaimStatus.AwaitingInformation, ClaimStatus.InAssessment);
                break;
            case AuditEventType.Approved:
                b.Status(ClaimStatus.InAssessment, ClaimStatus.Approved).Code(AuditFields.CoverageAlert, false);
                break;
            case AuditEventType.BackToAssessment:
                b.Status(ClaimStatus.Approved, ClaimStatus.InAssessment);
                break;
            case AuditEventType.Closed:
                b.Status(ClaimStatus.Approved, ClaimStatus.Closed)
                    .Code(AuditFields.Outcome, ClosureOutcome.Declined)
                    .Code(AuditFields.DeclineReason, "NotCovered")
                    .Code(AuditFields.OriginalClaimNumber, "UK-MOT-000123")
                    .Code(AuditFields.Release(1, AuditFields.ReleasePartCostType), CostType.Indemnity)
                    .Money(AuditFields.Release(1, AuditFields.ReleasePartAmount), null, new Money(500m, Gbp))
                    .Code(AuditFields.Release(1, AuditFields.ReleasePartMovementId), Movement)
                    .Code(AuditFields.Release(2, AuditFields.ReleasePartCostType), CostType.Expense)
                    .Money(AuditFields.Release(2, AuditFields.ReleasePartAmount), null, new Money(75.25m, Gbp))
                    .Code(AuditFields.Release(2, AuditFields.ReleasePartMovementId), Guid.NewGuid())
                    .Date(AuditFields.FollowUpDate, new DateOnly(2026, 12, 20), null)
                    .Assignee(null, StaffA);
                break;
            case AuditEventType.DuplicateRecorded:
                b.Code(AuditFields.DuplicateClaimNumber, "UK-MOT-000124");
                break;
            case AuditEventType.Reopened:
                b.Status(ClaimStatus.Closed, ClaimStatus.InAssessment)
                    .Code(AuditFields.PreviousOutcome, ClosureOutcome.Settled)
                    .Code(AuditFields.ReopenCount, 1)
                    .Assignee(StaffA, StaffB);
                break;
            case AuditEventType.TakenOver:
                b.Assignee(StaffA, StaffB);
                break;
            case AuditEventType.FollowUpDateSet:
                b.Date(AuditFields.FollowUpDate, new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 4));
                break;
            case AuditEventType.ReserveSet:
                b.Code(AuditFields.CostType, CostType.Indemnity)
                    .Code(AuditFields.ReserveMovementKind, ReserveMovementKind.Adjustment)
                    .Money(AuditFields.Total, new Money(1000m, Inr), new Money(800m, Inr))
                    .Money(AuditFields.Delta, null, new Money(-200m, Inr));
                break;
            case AuditEventType.PaymentRequested:
                b.Code(AuditFields.PaymentNumber, "UK-MOT-000123-P2")
                    .Code(AuditFields.CostType, CostType.Indemnity)
                    .Code(AuditFields.PayeeType, PayeeType.Repairer)
                    .Money(AuditFields.Gross, null, new Money(1200m, Gbp))
                    .Money(AuditFields.Excess, null, new Money(250m, Gbp))
                    .Money(AuditFields.Net, null, new Money(950m, Gbp))
                    .Code(AuditFields.RetryOfNumber, "UK-MOT-000123-P1");
                break;
            case AuditEventType.PaymentSent:
                b.Code(AuditFields.PaymentNumber, "UK-MOT-000123-P2")
                    .Code(AuditFields.PaymentStatus, PaymentStatus.Confirmed)
                    .Code(AuditFields.Reference, "SIM-20261216-0001")
                    .Money(AuditFields.Net, null, new Money(950m, Gbp));
                break;
            case AuditEventType.PaymentFailed:
                b.Code(AuditFields.PaymentNumber, "UK-MOT-000123-P2")
                    .Code(AuditFields.PaymentStatus, PaymentStatus.Failed)
                    .Code(AuditFields.FailureReason, "SimulatedRejection");
                break;
            case AuditEventType.PaymentCancelled:
                b.Code(AuditFields.PaymentNumber, "UK-MOT-000123-P2")
                    .Code(AuditFields.PaymentStatus, PaymentStatus.Cancelled);
                break;
            case AuditEventType.PaymentAuthorised:
            case AuditEventType.PaymentRejected:
                b.Code(AuditFields.PaymentNumber, "UK-MOT-000123-P2")
                    .Code(AuditFields.PaymentStatus, PaymentStatus.Authorised)
                    .Code(AuditFields.Approver, StaffA)
                    .Money(AuditFields.Threshold, null, new Money(5000m, Gbp))
                    .Money(AuditFields.AmountAtDecision, null, new Money(6000m, Gbp));
                break;
            case AuditEventType.FileNoteAdded:
            case AuditEventType.ClaimantEmailSent:
                break;
            case AuditEventType.RepairerMessageSent:
            case AuditEventType.RepairerReplyLogged:
                b.Code(AuditFields.RepairerId, Repairer).Code(AuditFields.AttachmentDocumentIds, [DocumentA]);
                break;
            case AuditEventType.DocumentAttached:
                b.Code(AuditFields.DocumentType, "RepairEstimate").Code(AuditFields.SizeBytes, 204_800);
                break;
            case AuditEventType.NotificationFailed:
                b.Code(AuditFields.TriggerEventType, AuditEventType.PaymentSent)
                    .Code(AuditFields.LetterTemplateKey, LetterTemplateKey.PaymentAdviceRepairer)
                    .Code(AuditFields.RecipientType, RecipientType.Repairer);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }

        return b.Build();
    }
}
