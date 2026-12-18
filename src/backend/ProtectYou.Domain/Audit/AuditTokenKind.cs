namespace ProtectYou.Domain.Audit;

/// <summary>Which builder method may write a token (LLD-2.10 "Summary tokens").</summary>
internal enum AuditTokenKind
{
    /// <summary>Written by <c>Status</c>.</summary>
    Status,

    /// <summary>Written by <c>Assignee</c>.</summary>
    Assignee,

    /// <summary>Written by <c>Date</c>.</summary>
    Date,

    /// <summary>Written by <c>Money</c>.</summary>
    Money,

    /// <summary>Written by <c>Code</c>.</summary>
    Fact,
}
