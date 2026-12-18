using ProtectYou.Application.Caseload;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Documents;

/// <summary>
/// One document opened for download (E16): the stream and what the response needs. The caller disposes the stream.
/// </summary>
/// <param name="Content">The file's content, positioned at the start.</param>
/// <param name="ContentType">The stored content type.</param>
/// <param name="FileName">The stored original file name.</param>
public sealed record DocumentDownload(Stream Content, string ContentType, string FileName);

/// <summary>
/// E16 download a document (US-45; FR-78; SEC-08, SEC-09). The document must belong to the claim in the route: a
/// document of another claim is <c>DOCUMENT_NOT_FOUND</c>. Both roles may read.
/// </summary>
/// <param name="readModel">The claim read model.</param>
/// <param name="store">The document file store.</param>
public sealed class GetDocumentContent(IClaimReadModel readModel, IDocumentStore store)
{
    /// <summary>Opens one document of a claim.</summary>
    /// <param name="number">The normalized claim number.</param>
    /// <param name="documentId">The document id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The opened document, <c>CLAIM_NOT_FOUND</c>, or <c>DOCUMENT_NOT_FOUND</c>.</returns>
    public async Task<Result<DocumentDownload>> ExecuteAsync(ClaimNumber number, Guid documentId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(number);

        var claimId = await readModel.FindClaimIdAsync(number, ct);
        if (claimId is null)
        {
            return Result<DocumentDownload>.Failure(DomainErrors.ClaimNotFound(number));
        }

        var reference = await readModel.FindDocumentContentAsync(claimId.Value, documentId, ct);
        if (reference is null)
        {
            return Result<DocumentDownload>.Failure(DomainErrors.DocumentNotFound());
        }

        return Result<DocumentDownload>.Success(
            new DocumentDownload(store.OpenRead(reference.StorageKey), reference.ContentType, reference.OriginalFileName));
    }
}
