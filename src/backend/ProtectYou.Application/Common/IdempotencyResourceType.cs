namespace ProtectYou.Application.Common;

/// <summary>
/// The kind of resource an idempotency record refers to (design.md "Tables", schema <c>platform</c>, column
/// <c>resource_type</c>; code audit T1.05 item 3; "T3.09 blocker ruling" item 1). Exactly the four designed values; the
/// store maps each to its column string with an explicit switch.
/// </summary>
public enum IdempotencyResourceType
{
    /// <summary>A payment; the reference is the payment number.</summary>
    Payment,

    /// <summary>A file note; the reference is its id.</summary>
    FileNote,

    /// <summary>A repairer message; the reference is its id.</summary>
    Message,

    /// <summary>A document; the reference is its id.</summary>
    Document,
}
