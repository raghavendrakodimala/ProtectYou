namespace ProtectYou.Domain.Audit;

/// <summary>
/// Non-personal summary of an audit event (LLD-2.3, LLD-2.10, LD-12), stored as <c>jsonb</c>. Persistence shape
/// (T1.01, LD-15); it is built only by <see cref="AuditSummaryBuilder"/> (T2.14).
/// </summary>
public sealed record AuditSummary
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private AuditSummary()
    {
    }

    /// <summary>Creates a summary; called only by <see cref="AuditSummaryBuilder.Build"/> (T2.14, INV-41).</summary>
    /// <param name="changes">Before/after changes, in the order they were added.</param>
    /// <param name="facts">Facts keyed by token.</param>
    internal AuditSummary(IReadOnlyList<AuditChange> changes, IReadOnlyDictionary<string, string> facts)
    {
        Changes = changes;
        Facts = facts;
    }

    /// <summary>Before/after changes.</summary>
    public IReadOnlyList<AuditChange> Changes { get; private set; } = [];

    /// <summary>Further facts as code-keyed stored values.</summary>
    public IReadOnlyDictionary<string, string> Facts { get; private set; } = new Dictionary<string, string>();
}
