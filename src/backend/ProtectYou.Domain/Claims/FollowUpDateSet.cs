using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The follow-up date was set (INV-20; LLD-2.10 <c>FollowUpDateSet</c>): no status change. Summary: the
/// <c>followUpDate</c> change; no reason; link: the claim.
/// </summary>
public sealed record FollowUpDateSet : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public FollowUpDateSet(AuditSummary summary, LinkedEntity link)
        : base(null, null, null, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.FollowUpDateSet;
}
