namespace ProtectYou.Domain.Audit;

/// <summary>
/// One before/after change in an audit summary (LLD-2.3 r7.3, LD-12). Holds codes and invariant stored values
/// only, never display text (H52). Persistence shape (T1.01, LD-15); built only by <see cref="AuditSummaryBuilder"/> (T2.14).
/// </summary>
public sealed record AuditChange
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private AuditChange()
    {
    }

    /// <summary>Creates a change; called only by <see cref="AuditSummaryBuilder"/> (T2.14, INV-41).</summary>
    /// <param name="field">Token of the changed field, from <see cref="AuditFields"/>.</param>
    /// <param name="before">Stored value before the change, or <see langword="null"/>.</param>
    /// <param name="after">Stored value after the change, or <see langword="null"/> when cleared.</param>
    internal AuditChange(string field, string? before, string? after)
    {
        Field = field;
        Before = before;
        After = after;
    }

    /// <summary>Code token of the changed field.</summary>
    public string Field { get; private set; } = null!;

    /// <summary>Stored value before the change; <see langword="null"/> when absent.</summary>
    public string? Before { get; private set; }

    /// <summary>Stored value after the change; <see langword="null"/> when absent.</summary>
    public string? After { get; private set; }
}
