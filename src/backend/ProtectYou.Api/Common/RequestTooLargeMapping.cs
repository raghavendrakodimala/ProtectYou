using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// The one place that chooses the error code of a 413 (LLD-2.11 "Empty 413 from body binding"; status-code rules, 413
/// row; SAR-2-05). Both 413 paths call it: <see cref="GlobalExceptionHandler"/> (a propagated Kestrel
/// <c>BadHttpRequestException</c>) and <see cref="RequestTooLargeWriter"/> (the empty 413 that minimal-API body binding
/// answers), so both give the same body.
/// </summary>
/// <remarks>
/// A 413 maps to <c>REQUEST_TOO_LARGE</c>, except on a document upload endpoint (E38–E40), which attaches
/// <see cref="DocumentUpload"/> with <c>.WithMetadata(RequestTooLargeMapping.DocumentUpload)</c>: there it is
/// <c>DOCUMENT_TOO_LARGE</c> (R4-1; extended by T7.03 for E40, and by T7.05 for E38 and E39 through the same marker).
/// </remarks>
public static class RequestTooLargeMapping
{
    /// <summary>The endpoint-metadata marker of a document upload endpoint (R4-1; attached by T7.03 and T7.05).</summary>
    public static readonly object DocumentUpload = new();

    /// <summary>The error a 413 on <paramref name="endpoint"/> is answered with.</summary>
    /// <param name="endpoint">The endpoint that was running, if any.</param>
    /// <returns><c>DOCUMENT_TOO_LARGE</c> for an endpoint carrying <see cref="DocumentUpload"/>; otherwise <c>REQUEST_TOO_LARGE</c>.</returns>
    public static DomainError ErrorFor(Endpoint? endpoint) =>
        endpoint?.Metadata.Contains(DocumentUpload) == true ? DomainErrors.DocumentTooLarge() : ApiErrors.RequestTooLarge();
}
