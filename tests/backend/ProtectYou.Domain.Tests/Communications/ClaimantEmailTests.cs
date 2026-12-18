using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Communications;

/// <summary>
/// The claimant email factory (S3, TS3.01; <see cref="Message.CreateClaimantEmail"/>; INV-04, INV-37, INV-05; US-68;
/// FR-142, FR-143; DOM-79): a Manager is refused first; the subject then the text are 1–4000 characters
/// (<c>TEXT_LENGTH_INVALID</c> naming the field); the email is outbound, has the Claimant recipient type, no repairer and a
/// subject, and takes the request's instant and a version 7 id.
/// </summary>
public sealed class ClaimantEmailTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 30, 0, TimeSpan.Zero);
    private static readonly MarketCode Uk = new("UK");
    private static readonly Guid ClaimId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch);
    private static readonly Actor Adjuster = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(1)), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Manager = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(2)), "Max Manager", Role.Manager);

    [Fact]
    public void A_Manager_is_refused_with_ROLE_NOT_PERMITTED_before_the_text_is_read()
    {
        var result = Message.CreateClaimantEmail(ClaimId, null, null, Manager, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(4001)]
    public void A_subject_outside_1_to_4000_is_refused_naming_the_subject_field(int? length)
    {
        var subject = length is null ? null : new string('s', length.Value);

        var result = Message.CreateClaimantEmail(ClaimId, subject, "Hello.", Adjuster, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal("TEXT_LENGTH_INVALID", result.Error.Code);
        Assert.Equal("subject", result.Error.Details["field"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(4001)]
    public void A_text_outside_1_to_4000_is_refused_naming_the_text_field(int? length)
    {
        var text = length is null ? null : new string('t', length.Value);

        var result = Message.CreateClaimantEmail(ClaimId, "About your complaint", text, Adjuster, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal("TEXT_LENGTH_INVALID", result.Error.Code);
        Assert.Equal("text", result.Error.Details["field"]);
        Assert.Equal([("min", (object)1L), ("max", 4000L)], result.Error.Args.Select(arg => (arg.Name, arg.Value)));
    }

    [Fact]
    public void The_subject_is_checked_before_the_text()
    {
        var result = Message.CreateClaimantEmail(ClaimId, null, null, Adjuster, Context());

        Assert.Equal("subject", result.Error.Details["field"]);
    }

    [Fact]
    public void The_email_is_outbound_to_the_claimant_with_no_repairer_and_the_request_instant()
    {
        var result = Message.CreateClaimantEmail(ClaimId, "About your complaint", "We have reviewed it.", Adjuster, Context());

        Assert.True(result.IsSuccess);
        var message = result.Value;
        Assert.Equal(ClaimId, message.ClaimId);
        Assert.Equal(RecipientType.Claimant, message.RecipientType);
        Assert.Null(message.RepairerId);
        Assert.Equal(MessageDirection.Outbound, message.Direction);
        Assert.Equal("About your complaint", message.Subject);
        Assert.Equal("We have reviewed it.", message.Text);
        Assert.Equal(Adjuster.UserId, message.RecordedBy);
        Assert.Equal(Now, message.OccurredAt);
        Assert.Equal(7, message.Id.Version);
        Assert.Empty(message.Attachments);
    }

    [Fact]
    public void Null_arguments_are_programming_errors()
    {
        Assert.Throws<ArgumentNullException>(() => Message.CreateClaimantEmail(ClaimId, "s", "t", null!, Context()));
        Assert.Throws<ArgumentNullException>(() => Message.CreateClaimantEmail(ClaimId, "s", "t", Adjuster, null!));
    }

    private static CommandContext Context()
    {
        var gbp = new Currency("GBP");
        var snapshot = new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 }),
            new Dictionary<MarketCode, MarketDefaults> { [Uk] = new(Uk, gbp, "Utc", 24, 48) },
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [new DeclineReasonDefinition("Other", new HashSet<MarketCode>(), requiresCoverageAlert: false)],
            ["Photo"],
            ["Pdf"],
            maxDocumentBytes: 10_485_760,
            maxDocumentsPerMessage: 3,
            notificationTriggers: new HashSet<string>(StringComparer.Ordinal) { "Approved" },
            inSettlementDays: 30);
        return new CommandContext(Now, DateOnly.FromDateTime(Now.UtcDateTime), snapshot);
    }
}
