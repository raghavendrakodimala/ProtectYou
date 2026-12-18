using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// File note factory (T2.15; LLD-2.2 <see cref="FileNote.Create"/>; INV-04, INV-37, INV-05; SAR-1-15; FR-84, FR-85;
/// DOM-53; AC-48.x): a non-Adjuster is refused first, the text is 1–4000 characters (configured
/// <c>NoteText</c>), the id is a version 7 id from the request's instant (LD-04), and a closed claim accepts a note.
/// </summary>
public sealed class FileNoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 30, 0, TimeSpan.Zero);
    private static readonly Guid ClaimId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch);
    private static readonly Actor Adjuster = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(1)), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Manager = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(2)), "Max Manager", Role.Manager);

    [Fact]
    public void Manager_is_refused_with_ROLE_NOT_PERMITTED()
    {
        var result = FileNote.Create(ClaimId, Manager, "A valid note.", Context());

        Assert.False(result.IsSuccess);
        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
    }

    [Fact]
    public void Role_is_checked_before_the_text()
    {
        var result = FileNote.Create(ClaimId, Manager, null, Context());

        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(4001)]
    public void Text_outside_1_to_4000_is_refused_with_TEXT_LENGTH_INVALID(int? length)
    {
        var text = length is null ? null : new string('n', length.Value);

        var result = FileNote.Create(ClaimId, Adjuster, text, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal("TEXT_LENGTH_INVALID", result.Error.Code);
        Assert.Null(result.Error.Variant);
        Assert.Equal("text", result.Error.Details["field"]);
        Assert.Equal([("min", (object)1L), ("max", 4000L)], result.Error.Args.Select(arg => (arg.Name, arg.Value)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4000)]
    public void Text_of_1_or_4000_characters_is_accepted_verbatim(int length)
    {
        var text = new string('n', length);

        var result = FileNote.Create(ClaimId, Adjuster, text, Context());

        Assert.True(result.IsSuccess);
        Assert.Equal(text, result.Value.Text);
    }

    [Fact]
    public void Note_records_claim_author_and_request_instant_with_a_version_7_id()
    {
        const string text = "  Called the claimant; photos to follow.  ";

        var note = FileNote.Create(ClaimId, Adjuster, text, Context()).Value;

        Assert.Equal(ClaimId, note.ClaimId);
        Assert.Equal(Adjuster.UserId, note.AuthorId);
        Assert.Equal(Now, note.CreatedAt);
        Assert.Equal(text, note.Text);
        Assert.Equal(7, note.Id.Version);
        Assert.Equal(Now.ToUnixTimeMilliseconds(), UnixMillisecondsOf(note.Id));
    }

    [Fact]
    public void Configured_note_rule_is_read_from_the_snapshot()
    {
        var context = Context(noteText: new LengthRule(5, 10));

        Assert.Equal("TEXT_LENGTH_INVALID", FileNote.Create(ClaimId, Adjuster, "four", context).Error.Code);
        Assert.True(FileNote.Create(ClaimId, Adjuster, "fives", context).IsSuccess);
    }

    [Fact]
    public void Closed_claim_accepts_a_note()
    {
        var claim = new ClaimBuilder().WithStatus(ClaimStatus.Closed).Build();

        var result = FileNote.Create(claim.Id, Adjuster, "Note after closure.", Context());

        Assert.True(result.IsSuccess);
        Assert.Equal(claim.Id, result.Value.ClaimId);
    }

    [Fact]
    public void Null_actor_or_context_is_a_programming_error()
    {
        Assert.Throws<ArgumentNullException>(() => FileNote.Create(ClaimId, null!, "text", Context()));
        Assert.Throws<ArgumentNullException>(() => FileNote.Create(ClaimId, Adjuster, "text", null!));
    }

    /// <summary>The 48-bit Unix millisecond timestamp of a version 7 id (RFC 9562).</summary>
    private static long UnixMillisecondsOf(Guid id) => Convert.ToInt64(id.ToString("N")[..12], 16);

    private static CommandContext Context(LengthRule? noteText = null)
    {
        var uk = new MarketCode("UK");
        var gbp = new Currency("GBP");
        var snapshot = new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 }),
            new Dictionary<MarketCode, MarketDefaults> { [uk] = new(uk, gbp, "Utc", 24, 48) },
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            noteText ?? new LengthRule(1, 4000),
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
