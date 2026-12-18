using ProtectYou.Domain.Audit;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Audit;

/// <summary>
/// Unit tests for <see cref="AuditEvent.Create"/> (T3.08 B-1; LLD-2.3 "Creating persisted reference and audit rows from
/// code"; LD-03, LD-14, LD-16): one valid row per <see cref="AuditEventType"/> member, and one failing case per guard.
/// </summary>
public sealed class AuditEventTests
{
    private static readonly Guid Id = Guid.Parse("0197a000-0000-7000-8000-0000000000a1");
    private static readonly Guid ClaimId = Guid.Parse("0197a000-0000-7000-8000-0000000000a2");
    private static readonly Guid ActorId = Guid.Parse("0197a000-0000-7000-8000-0000000000a3");
    private static readonly Guid RelatedId = Guid.Parse("0197a000-0000-7000-8000-0000000000a4");
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);
    private static readonly LinkedEntity Link = new(LinkedEntityType.Claim, ClaimId);

    private static readonly AuditSummary EmptySummary =
        new AuditSummaryBuilder(new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 })).Build();

    private static readonly HashSet<AuditEventType> NonBumping =
    [
        AuditEventType.DuplicateRecorded,
        AuditEventType.FileNoteAdded,
        AuditEventType.RepairerMessageSent,
        AuditEventType.RepairerReplyLogged,
        AuditEventType.DocumentAttached,
        AuditEventType.NotificationFailed,
        AuditEventType.ClaimantEmailSent,
    ];

    public static TheoryData<AuditEventType> EveryType() => [.. Enum.GetValues<AuditEventType>()];

    [Theory]
    [MemberData(nameof(EveryType))]
    public void Create_accepts_a_valid_row_for_every_event_type(AuditEventType type)
    {
        var (actor, version, link, related) = ValidShape(type);

        var row = AuditEvent.Create(Id, ClaimId, type, actor, Now, version, EmptySummary, "A reason.", link, related);

        Assert.Equal(Id, row.Id);
        Assert.Equal(ClaimId, row.ClaimId);
        Assert.Equal(type, row.Type);
        Assert.Equal(actor, row.ActorId);
        Assert.Equal(Now, row.OccurredAt);
        Assert.Equal(version, row.ClaimVersion);
        Assert.Same(EmptySummary, row.Summary);
        Assert.Equal("A reason.", row.Reason);
        Assert.Equal(link, row.Link);
        Assert.Equal(related, row.RelatedEventId);
    }

    [Theory]
    [MemberData(nameof(EveryType))]
    public void Create_refuses_the_wrong_version_presence_for_every_event_type(AuditEventType type)
    {
        var (actor, version, link, related) = ValidShape(type);
        int? wrong = version is null ? 3 : null;

        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, type, actor, Now, wrong, EmptySummary, null, link, related));
        Assert.Equal("claimVersion", ex.ParamName);
    }

    [Fact]
    public void Create_accepts_a_null_reason()
    {
        var row = AuditEvent.Create(Id, ClaimId, AuditEventType.PickedUp, ActorId, Now, 2, EmptySummary, null, Link, null);
        Assert.Null(row.Reason);
    }

    [Fact]
    public void Create_refuses_an_empty_id()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Guid.Empty, ClaimId, AuditEventType.PickedUp, ActorId, Now, 2, EmptySummary, null, Link, null));
        Assert.Equal("id", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_an_empty_claim_id()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, Guid.Empty, AuditEventType.PickedUp, ActorId, Now, 2, EmptySummary, null, Link, null));
        Assert.Equal("claimId", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_an_undefined_type()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => AuditEvent.Create(Id, ClaimId, (AuditEventType)99, ActorId, Now, 2, EmptySummary, null, Link, null));
        Assert.Equal("type", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_a_null_summary()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.PickedUp, ActorId, Now, 2, null!, null, Link, null));
        Assert.Equal("summary", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_a_missing_actor_on_a_staff_event()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.PickedUp, null, Now, 2, EmptySummary, null, Link, null));
        Assert.Equal("actorId", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_an_actor_on_NotificationFailed()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.NotificationFailed, ActorId, Now, null, EmptySummary, null, null, RelatedId));
        Assert.Equal("actorId", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_an_empty_actor_id()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.PickedUp, Guid.Empty, Now, 2, EmptySummary, null, Link, null));
        Assert.Equal("actorId", ex.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_refuses_a_version_below_one(int version)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.PickedUp, ActorId, Now, version, EmptySummary, null, Link, null));
        Assert.Equal("claimVersion", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_a_non_utc_offset()
    {
        var local = new DateTimeOffset(2026, 12, 17, 9, 30, 0, TimeSpan.FromHours(1));
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.PickedUp, ActorId, local, 2, EmptySummary, null, Link, null));
        Assert.Equal("occurredAt", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_a_missing_link()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.PickedUp, ActorId, Now, 2, EmptySummary, null, null, null));
        Assert.Equal("link", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_a_link_on_NotificationFailed()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.NotificationFailed, null, Now, null, EmptySummary, null, Link, RelatedId));
        Assert.Equal("link", ex.ParamName);
    }

    [Theory]
    [InlineData(AuditEventType.NotificationFailed)]
    [InlineData(AuditEventType.DuplicateRecorded)]
    public void Create_refuses_a_missing_related_event_where_one_is_required(AuditEventType type)
    {
        var (actor, version, link, _) = ValidShape(type);
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, type, actor, Now, version, EmptySummary, null, link, null));
        Assert.Equal("relatedEventId", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_a_related_event_on_another_type()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.Closed, ActorId, Now, 2, EmptySummary, null, Link, RelatedId));
        Assert.Equal("relatedEventId", ex.ParamName);
    }

    [Fact]
    public void Create_refuses_an_empty_related_event_id()
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.DuplicateRecorded, ActorId, Now, null, EmptySummary, null, Link, Guid.Empty));
        Assert.Equal("relatedEventId", ex.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Create_refuses_an_empty_or_white_space_reason(string reason)
    {
        var ex = Assert.Throws<ArgumentException>(() => AuditEvent.Create(Id, ClaimId, AuditEventType.TakenOver, ActorId, Now, 2, EmptySummary, reason, Link, null));
        Assert.Equal("reason", ex.ParamName);
    }

    /// <summary>The valid actor, version, link and related event for a type, written from LLD-2.10 independently of the Domain.</summary>
    private static (Guid? Actor, int? Version, LinkedEntity? Link, Guid? Related) ValidShape(AuditEventType type) =>
        (
            type == AuditEventType.NotificationFailed ? null : ActorId,
            NonBumping.Contains(type) ? null : 7,
            type == AuditEventType.NotificationFailed ? null : Link,
            type is AuditEventType.NotificationFailed or AuditEventType.DuplicateRecorded ? RelatedId : null);
}
