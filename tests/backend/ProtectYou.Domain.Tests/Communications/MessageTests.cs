using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Communications;

/// <summary>
/// Repairer message factories (T2.15; LLD-2.3 <see cref="Message.CreateOutbound"/>, <see cref="Message.LogInbound"/>,
/// <see cref="Message.CheckAttachmentCount"/>; INV-04, INV-37, INV-38, INV-46, INV-05; SAR-1-15; FR-79…FR-83, FR-85;
/// DOM-30, DOM-31, H49; AC-46.1): each factory refuses a non-Adjuster first; the repairer must serve the claim's
/// market (<c>RECIPIENT_NOT_ALLOWED</c> with <c>market</c>); the text is 1–4000 characters; more than
/// <c>MaxDocumentsPerMessage</c> documents is <c>MESSAGE_DOCUMENT_LIMIT_EXCEEDED</c>; a closed claim accepts messages.
/// </summary>
public sealed class MessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 30, 0, TimeSpan.Zero);
    private static readonly MarketCode Uk = new("UK");
    private static readonly MarketCode Ie = new("IE");
    private static readonly Guid ClaimId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch);
    private static readonly Actor Adjuster = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(1)), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Manager = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(2)), "Max Manager", Role.Manager);
    private static readonly Repairer UkRepairer = RepairerIn(Uk);
    private static readonly Repairer IeRepairer = RepairerIn(Ie);

    /// <summary>A factory of a message: outbound or inbound.</summary>
    public delegate Result<Message> Factory(Guid claimId, MarketCode claimMarket, Repairer repairer, string? text, Actor actor, CommandContext ctx);

    public static TheoryData<MessageDirection> Directions => [MessageDirection.Outbound, MessageDirection.Inbound];

    [Fact]
    public void CreateOutbound_refuses_a_Manager_with_ROLE_NOT_PERMITTED()
    {
        var result = Message.CreateOutbound(ClaimId, Uk, UkRepairer, "Please send the estimate.", Manager, Context());

        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
    }

    [Fact]
    public void LogInbound_refuses_a_Manager_with_ROLE_NOT_PERMITTED()
    {
        var result = Message.LogInbound(ClaimId, Uk, UkRepairer, "Estimate attached.", Manager, Context());

        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
    }

    [Fact]
    public void CheckAttachmentCount_refuses_a_Manager_with_ROLE_NOT_PERMITTED()
    {
        var error = Message.CheckAttachmentCount(Manager, 0, Context().Defaults);

        Assert.NotNull(error);
        Assert.Equal("ROLE_NOT_PERMITTED", error.Code);
    }

    [Theory]
    [MemberData(nameof(Directions))]
    public void Role_is_checked_before_recipient_and_text(MessageDirection direction)
    {
        var result = For(direction)(ClaimId, Uk, IeRepairer, null, Manager, Context());

        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
    }

    [Fact]
    public void CheckAttachmentCount_checks_role_before_the_count()
    {
        var error = Message.CheckAttachmentCount(Manager, 4, Context().Defaults);

        Assert.Equal("ROLE_NOT_PERMITTED", error!.Code);
    }

    [Theory]
    [MemberData(nameof(Directions))]
    public void Repairer_of_another_market_is_refused_with_RECIPIENT_NOT_ALLOWED_naming_the_claim_market(MessageDirection direction)
    {
        var result = For(direction)(ClaimId, Uk, IeRepairer, "Hello.", Adjuster, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal("RECIPIENT_NOT_ALLOWED", result.Error.Code);
        Assert.Null(result.Error.Variant);
        var market = Assert.Single(result.Error.Args);
        Assert.Equal(("market", MessageArgKind.Code, (object)"UK"), (market.Name, market.Kind, market.Value));
    }

    [Theory]
    [MemberData(nameof(Directions))]
    public void Recipient_is_checked_before_the_text(MessageDirection direction)
    {
        var result = For(direction)(ClaimId, Uk, IeRepairer, null, Adjuster, Context());

        Assert.Equal("RECIPIENT_NOT_ALLOWED", result.Error.Code);
    }

    [Fact]
    public void Vendor_variant_names_the_claim_market_for_the_application_when_a_vendor_id_was_sent()
    {
        // The factories take a resolved Repairer (LLD-2.3), so a vendor id never reaches them; the use case that
        // resolves the id (T7.05) refuses it with this Domain-produced variant (LLD-2.7, producer D).
        var error = DomainErrors.RecipientNotAllowedVendor(Uk);

        Assert.Equal(("RECIPIENT_NOT_ALLOWED", "Vendor"), (error.Code, error.Variant));
        var market = Assert.Single(error.Args);
        Assert.Equal(("market", MessageArgKind.Code, (object)"UK"), (market.Name, market.Kind, market.Value));
    }

    [Theory]
    [InlineData(MessageDirection.Outbound, null)]
    [InlineData(MessageDirection.Outbound, 0)]
    [InlineData(MessageDirection.Outbound, 4001)]
    [InlineData(MessageDirection.Inbound, null)]
    [InlineData(MessageDirection.Inbound, 0)]
    [InlineData(MessageDirection.Inbound, 4001)]
    public void Text_outside_1_to_4000_is_refused_with_TEXT_LENGTH_INVALID(MessageDirection direction, int? length)
    {
        var text = length is null ? null : new string('m', length.Value);

        var result = For(direction)(ClaimId, Uk, UkRepairer, text, Adjuster, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal("TEXT_LENGTH_INVALID", result.Error.Code);
        Assert.Equal("text", result.Error.Details["field"]);
        Assert.Equal([("min", (object)1L), ("max", 4000L)], result.Error.Args.Select(arg => (arg.Name, arg.Value)));
    }

    [Theory]
    [InlineData(MessageDirection.Outbound, 1)]
    [InlineData(MessageDirection.Outbound, 4000)]
    [InlineData(MessageDirection.Inbound, 1)]
    [InlineData(MessageDirection.Inbound, 4000)]
    public void Text_of_1_or_4000_characters_is_accepted_verbatim(MessageDirection direction, int length)
    {
        var text = new string('m', length);

        var result = For(direction)(ClaimId, Uk, UkRepairer, text, Adjuster, Context());

        Assert.True(result.IsSuccess);
        Assert.Equal(text, result.Value.Text);
    }

    [Fact]
    public void Text_rule_is_the_configured_message_rule()
    {
        var context = Context(messageText: new LengthRule(5, 10));

        Assert.Equal("TEXT_LENGTH_INVALID", Message.CreateOutbound(ClaimId, Uk, UkRepairer, "four", Adjuster, context).Error.Code);
        Assert.True(Message.LogInbound(ClaimId, Uk, UkRepairer, "fives", Adjuster, context).IsSuccess);
    }

    [Theory]
    [MemberData(nameof(Directions))]
    public void Message_records_claim_repairer_direction_actor_and_request_instant_with_a_version_7_id(MessageDirection direction)
    {
        const string text = "Please confirm the repair start date.";

        var message = For(direction)(ClaimId, Uk, UkRepairer, text, Adjuster, Context()).Value;

        Assert.Equal(ClaimId, message.ClaimId);
        Assert.Equal(UkRepairer.Id, message.RepairerId);
        Assert.Equal(direction, message.Direction);
        Assert.Equal(text, message.Text);
        Assert.Equal(Adjuster.UserId, message.RecordedBy);
        Assert.Equal(Now, message.OccurredAt);
        Assert.Empty(message.Attachments);
        Assert.Equal(7, message.Id.Version);
        Assert.Equal(Now.ToUnixTimeMilliseconds(), Convert.ToInt64(message.Id.ToString("N")[..12], 16));
    }

    [Theory]
    [MemberData(nameof(Directions))]
    public void Closed_claim_accepts_a_message(MessageDirection direction)
    {
        var claim = new ClaimBuilder(new PolicyTermsBuilder().Build()).WithStatus(ClaimStatus.Closed).Build();

        var result = For(direction)(claim.Id, claim.Market, RepairerIn(claim.Market), "After closure.", Adjuster, Context());

        Assert.True(result.IsSuccess);
        Assert.Equal(claim.Id, result.Value.ClaimId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void Up_to_MaxDocumentsPerMessage_documents_are_allowed(int count)
    {
        Assert.Null(Message.CheckAttachmentCount(Adjuster, count, Context().Defaults));
    }

    [Fact]
    public void More_than_MaxDocumentsPerMessage_is_refused_with_MESSAGE_DOCUMENT_LIMIT_EXCEEDED()
    {
        var error = Message.CheckAttachmentCount(Adjuster, 4, Context().Defaults);

        Assert.NotNull(error);
        Assert.Equal("MESSAGE_DOCUMENT_LIMIT_EXCEEDED", error.Code);
        var max = Assert.Single(error.Args);
        Assert.Equal(("maxDocuments", MessageArgKind.Number, (object)3L), (max.Name, max.Kind, max.Value));
        Assert.Equal(3, error.Details["maxDocuments"]);
    }

    [Fact]
    public void Document_limit_is_the_configured_value()
    {
        var defaults = Context(maxDocumentsPerMessage: 1).Defaults;

        Assert.Null(Message.CheckAttachmentCount(Adjuster, 1, defaults));
        Assert.Equal("MESSAGE_DOCUMENT_LIMIT_EXCEEDED", Message.CheckAttachmentCount(Adjuster, 2, defaults)!.Code);
    }

    [Fact]
    public void Negative_document_count_or_null_arguments_are_programming_errors()
    {
        var context = Context();
        Assert.Throws<ArgumentOutOfRangeException>(() => Message.CheckAttachmentCount(Adjuster, -1, context.Defaults));
        Assert.Throws<ArgumentNullException>(() => Message.CheckAttachmentCount(null!, 0, context.Defaults));
        Assert.Throws<ArgumentNullException>(() => Message.CheckAttachmentCount(Adjuster, 0, null!));
        Assert.Throws<ArgumentNullException>(() => Message.CreateOutbound(ClaimId, null!, UkRepairer, "x", Adjuster, context));
        Assert.Throws<ArgumentNullException>(() => Message.CreateOutbound(ClaimId, Uk, null!, "x", Adjuster, context));
        Assert.Throws<ArgumentNullException>(() => Message.LogInbound(ClaimId, Uk, UkRepairer, "x", null!, context));
        Assert.Throws<ArgumentNullException>(() => Message.LogInbound(ClaimId, Uk, UkRepairer, "x", Adjuster, null!));
    }

    private static Factory For(MessageDirection direction) =>
        direction == MessageDirection.Outbound ? Message.CreateOutbound : Message.LogInbound;

    private static Repairer RepairerIn(MarketCode market)
    {
        var repairer = PrivateAccess.Create<Repairer>();
        PrivateAccess.Set(repairer, nameof(Repairer.Id), Guid.CreateVersion7());
        PrivateAccess.Set(repairer, nameof(Repairer.Name), "Test Repairer");
        PrivateAccess.Set(repairer, nameof(Repairer.Type), RepairerType.MotorRepairer);
        PrivateAccess.Set(repairer, nameof(Repairer.Market), market);
        return repairer;
    }

    private static CommandContext Context(LengthRule? messageText = null, int maxDocumentsPerMessage = 3)
    {
        var gbp = new Currency("GBP");
        var snapshot = new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 }),
            new Dictionary<MarketCode, MarketDefaults> { [Uk] = new(Uk, gbp, "Utc", 24, 48) },
            new LengthRule(10, 1000),
            messageText ?? new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [new DeclineReasonDefinition("Other", new HashSet<MarketCode>(), requiresCoverageAlert: false)],
            ["Photo"],
            ["Pdf"],
            maxDocumentBytes: 10_485_760,
            maxDocumentsPerMessage: maxDocumentsPerMessage,
            notificationTriggers: new HashSet<string>(StringComparer.Ordinal) { "Approved" },
            inSettlementDays: 30);
        return new CommandContext(Now, DateOnly.FromDateTime(Now.UtcDateTime), snapshot);
    }
}
