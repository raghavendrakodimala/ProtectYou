using ProtectYou.Domain.Claims;

namespace ProtectYou.Application.Common;

/// <summary>
/// What the Api hands the pipeline for one command (design.md "Pipeline signatures (G-1)"; CP-2, CP-3).
/// </summary>
/// <param name="ClaimNumber">The bound route value, normalized.</param>
/// <param name="IdempotencyKey">The <c>IdempotencyKeyBinder</c> result (CP-2).</param>
/// <param name="FingerprintHash">The <c>RequestFingerprint.Compute</c> result, or the multipart variant (T7.03).</param>
/// <param name="ExpectedVersion">The <c>IfMatchBinder</c> result: required by a versioned command, null for an append.</param>
public sealed record CommandEnvelope(
    ClaimNumber ClaimNumber,
    string IdempotencyKey,
    string FingerprintHash,
    int? ExpectedVersion);
