using ProtectYou.Domain.Claims;

namespace ProtectYou.Application.Common;

/// <summary>
/// The outcome reference an idempotency record holds (LD-05, SA-Q1, HLD-6.3; "T3.09 blocker ruling" item 1): the request
/// fingerprint hash, the HTTP status of the committed outcome, the claim, the created or changed resource and the
/// committed version. Never a response body and never a personal or free-text value; a replay re-assembles the body from
/// the current state (CP-3). A P4 positional record (H54-1).
/// </summary>
/// <param name="FingerprintHash">The SHA-256 request fingerprint (<see cref="RequestFingerprint"/>), lowercase hex.</param>
/// <param name="ResponseStatus">The HTTP status of the committed outcome (200–299; refusals are never stored, CP-6).</param>
/// <param name="ClaimId">The claim, when the command has one (together with <paramref name="ClaimNumber"/>).</param>
/// <param name="ClaimNumber">The claim number, when the command has one (together with <paramref name="ClaimId"/>).</param>
/// <param name="ResourceType">The created or changed resource kind (together with <paramref name="ResourceRef"/>).</param>
/// <param name="ResourceRef">The payment number or item id (together with <paramref name="ResourceType"/>).</param>
/// <param name="CommittedVersion">The committed claim version of a versioned command.</param>
public sealed record IdempotencyOutcome(
    string FingerprintHash,
    int ResponseStatus,
    Guid? ClaimId,
    ClaimNumber? ClaimNumber,
    IdempotencyResourceType? ResourceType,
    string? ResourceRef,
    int? CommittedVersion);
