namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// One row of <c>platform.idempotency_records</c> (design.md "Tables", schema <c>platform</c>; LD-05, SA-Q1, DOM-45).
/// An Infrastructure-only record with no Domain type, used only by the command pipeline's idempotency store. It holds
/// the outcome reference only: status, claim id and number, the created or changed resource reference, the committed
/// version and the request fingerprint hash; never a response body and never a personal or free-text value.
/// </summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord()
    {
    }

    /// <summary>Creates a record with every column.</summary>
    /// <param name="id">The record id.</param>
    /// <param name="actorId">The staff user who sent the request.</param>
    /// <param name="idempotencyKey">The <c>Idempotency-Key</c> header value.</param>
    /// <param name="fingerprintHash">The SHA-256 hash of the request fingerprint.</param>
    /// <param name="responseStatus">The HTTP status of the committed outcome.</param>
    /// <param name="claimId">The claim, when the command has one.</param>
    /// <param name="claimNumber">The claim number, when the command has one.</param>
    /// <param name="resourceType">The created or changed resource kind (<c>Payment</c>, <c>FileNote</c>, <c>Message</c>, <c>Document</c>).</param>
    /// <param name="resourceRef">The payment number or item id.</param>
    /// <param name="committedVersion">The committed claim version of a versioned command.</param>
    /// <param name="createdAt">When the record was written.</param>
    internal IdempotencyRecord(
        Guid id,
        Guid actorId,
        string idempotencyKey,
        string fingerprintHash,
        int responseStatus,
        Guid? claimId,
        string? claimNumber,
        string? resourceType,
        string? resourceRef,
        int? committedVersion,
        DateTimeOffset createdAt)
    {
        Id = id;
        ActorId = actorId;
        IdempotencyKey = idempotencyKey;
        FingerprintHash = fingerprintHash;
        ResponseStatus = responseStatus;
        ClaimId = claimId;
        ClaimNumber = claimNumber;
        ResourceType = resourceType;
        ResourceRef = resourceRef;
        CommittedVersion = committedVersion;
        CreatedAt = createdAt;
    }

    /// <summary>The record id.</summary>
    public Guid Id { get; private set; }

    /// <summary>The staff user who sent the request.</summary>
    public Guid ActorId { get; private set; }

    /// <summary>The <c>Idempotency-Key</c> header value.</summary>
    public string IdempotencyKey { get; private set; } = null!;

    /// <summary>The SHA-256 hash of the request fingerprint.</summary>
    public string FingerprintHash { get; private set; } = null!;

    /// <summary>The HTTP status of the committed outcome.</summary>
    public int ResponseStatus { get; private set; }

    /// <summary>The claim, when the command has one.</summary>
    public Guid? ClaimId { get; private set; }

    /// <summary>The claim number, when the command has one.</summary>
    public string? ClaimNumber { get; private set; }

    /// <summary>The created or changed resource kind (<c>Payment</c>, <c>FileNote</c>, <c>Message</c>, <c>Document</c>).</summary>
    public string? ResourceType { get; private set; }

    /// <summary>The payment number or item id.</summary>
    public string? ResourceRef { get; private set; }

    /// <summary>The committed claim version of a versioned command.</summary>
    public int? CommittedVersion { get; private set; }

    /// <summary>When the record was written.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
}
