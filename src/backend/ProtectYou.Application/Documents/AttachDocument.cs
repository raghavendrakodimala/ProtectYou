using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Documents;

/// <summary>
/// What the Api hands <see cref="AttachDocument"/> for one upload (E40): the bound route claim, the idempotency key, the
/// endpoint facts the multipart fingerprint hashes, the two form fields and the file's stream. A P4 data carrier.
/// </summary>
/// <param name="ClaimNumber">The bound route value, normalized.</param>
/// <param name="IdempotencyKey">The <c>IdempotencyKeyBinder</c> result (CP-2).</param>
/// <param name="Method">The HTTP method (fingerprint head).</param>
/// <param name="RoutePattern">The endpoint's route pattern text (fingerprint head).</param>
/// <param name="Type">The document type, already checked against the configured list by the Api (R1-1).</param>
/// <param name="ConfirmedClaimNumber">The <c>confirmedClaimNumber</c> field as received; empty when the user typed nothing.</param>
/// <param name="FileName">The file name as uploaded; normalised when filed (SEC-08).</param>
/// <param name="Content">The file's content as it streams in; read once by the use case.</param>
public sealed record AttachDocumentInput(
    ClaimNumber ClaimNumber,
    string IdempotencyKey,
    string Method,
    string RoutePattern,
    DocumentType Type,
    string ConfirmedClaimNumber,
    string? FileName,
    Stream Content);

/// <summary>
/// E40 attach a document (US-43, US-44; FR-73…FR-77; SQ-09; G-1 "Order in the upload use cases"). In this order: load the
/// claim; <see cref="DocumentRecord.CheckUpload"/> (role 403, then confirmation 422) before any file byte is read;
/// idempotency key lookup; a found key streams the file to its hash only and lets the pipeline replay or refuse; a new
/// key files the file (<see cref="FileSignature"/> and <see cref="DocumentFileRules"/> run before the first write) and
/// runs <see cref="CommandPipeline.ExecuteAppendAsync"/> with the multipart fingerprint. The request token is honoured
/// until the file is on disk; the pipeline then works token-free (R8-1, S54-07).
/// </summary>
/// <param name="currentActor">The signed-in staff member.</param>
/// <param name="claims">The claim store (the header load).</param>
/// <param name="idempotency">The idempotency store (the key lookup).</param>
/// <param name="filing">Hashes and files the content, and deletes it on failure.</param>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="readModel">The document read (the describe step).</param>
/// <param name="flagFacts">The flags read (the describe step).</param>
/// <param name="defaults">The business defaults.</param>
public sealed class AttachDocument(
    ICurrentActor currentActor,
    IClaimStore claims,
    IIdempotencyStore idempotency,
    DocumentFiling filing,
    CommandPipeline pipeline,
    IClaimReadModel readModel,
    IFlagFactsQuery flagFacts,
    IBusinessDefaults defaults)
{
    private const string ClaimNumberRouteKey = "claimNumber";
    private const string DocumentTypeField = "documentType";
    private const string ConfirmedClaimNumberField = "confirmedClaimNumber";

    /// <summary>Attaches the document, or replays or refuses it.</summary>
    /// <param name="input">The upload.</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The outcome: 201 with the document and flags, a refusal, or a reused key.</returns>
    public async Task<CommandOutcome<AppendResult<DocumentRow>>> ExecuteAsync(AttachDocumentInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);

        var actor = currentActor.Actor;

        // 1. Load the claim header; 2. role, then confirmation, before any file byte is read.
        var loaded = await claims.LoadAsync(input.ClaimNumber, ct);
        if (loaded is null)
        {
            return new CommandOutcome<AppendResult<DocumentRow>>.Refused(DomainErrors.ClaimNotFound(input.ClaimNumber));
        }

        if (DocumentRecord.CheckUpload(loaded.Claim.Number, input.ConfirmedClaimNumber, actor) is { } refusal)
        {
            return new CommandOutcome<AppendResult<DocumentRow>>.Refused(refusal);
        }

        List<KeyValuePair<string, string>> fields =
        [
            new(DocumentTypeField, input.Type.ToString()),
            new(ConfirmedClaimNumberField, input.ConfirmedClaimNumber),
        ];
        var routeValues = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ClaimNumberRouteKey] = input.ClaimNumber.Value,
        };

        // 3. The key lookup: a known key streams to the hash only and the pipeline's CP-3 replays or refuses.
        if (await idempotency.FindAsync(actor.UserId, input.IdempotencyKey, ct) is not null)
        {
            var hash = await filing.HashOnlyAsync(input.Content, ct);
            return await RunAsync(input, fields, routeValues, [hash], filed: null, ct);
        }

        // 4. A new key: detect and check before the first write, then stream to the store.
        var filedResult = await filing.FileAsync(input.Content, input.FileName, ct);
        if (!filedResult.IsSuccess)
        {
            return new CommandOutcome<AppendResult<DocumentRow>>.Refused(filedResult.Error);
        }

        var filed = filedResult.Value;
        try
        {
            return await RunAsync(input, fields, routeValues, [filed.Sha256], filed, ct);
        }
        catch
        {
            // The pipeline discards on every path it controls; a throw before it started must not leave the file.
            filing.Discard([filed.Facts.StorageKey]);
            throw;
        }
    }

    private Task<CommandOutcome<AppendResult<DocumentRow>>> RunAsync(
        AttachDocumentInput input,
        IReadOnlyList<KeyValuePair<string, string>> fields,
        IReadOnlyDictionary<string, string> routeValues,
        IReadOnlyList<string> fileHashes,
        FiledFile? filed,
        CancellationToken ct)
    {
        var envelope = new CommandEnvelope(
            input.ClaimNumber,
            input.IdempotencyKey,
            RequestFingerprint.ComputeMultipart(input.Method, input.RoutePattern, routeValues, fields, fileHashes),
            ExpectedVersion: null);
        return pipeline.ExecuteAppendAsync(envelope, new Steps(input, filed, readModel, flagFacts, defaults), ct);
    }

    /// <summary>The append steps of one upload. <paramref name="filed"/> is null on the found-key branch, where <see cref="Act"/> never runs.</summary>
    private sealed class Steps(
        AttachDocumentInput input,
        FiledFile? filed,
        IClaimReadModel readModel,
        IFlagFactsQuery flagFacts,
        IBusinessDefaults defaults) : IAppendCommandSteps<DocumentRecord, AppendResult<DocumentRow>>
    {
        /// <inheritdoc />
        public IdempotencyResourceType ResourceType => IdempotencyResourceType.Document;

        /// <inheritdoc />
        public IReadOnlyList<string> WrittenStorageKeys => filed is null ? [] : [filed.Facts.StorageKey];

        /// <inheritdoc />
        public Result<DocumentRecord> Act(LoadedClaim loaded, Actor actor, CommandContext ctx)
        {
            if (filed is null)
            {
                throw new InvalidOperationException("The idempotency key was found before streaming, so no file was written to attach.");
            }

            return DocumentRecord.Create(
                loaded.Claim.Id,
                loaded.Claim.Number,
                input.ConfirmedClaimNumber,
                input.Type,
                filed.Facts,
                actor,
                ctx);
        }

        /// <inheritdoc />
        public string Stage(DocumentRecord act, IUnitOfWork unitOfWork, Actor actor, CommandContext ctx)
        {
            ArgumentNullException.ThrowIfNull(act);
            ArgumentNullException.ThrowIfNull(unitOfWork);

            unitOfWork.Add(act);
            unitOfWork.Add(AuditEventFactory.DocumentAttached(act, actor, ctx));
            return act.Id.ToString();
        }

        /// <inheritdoc />
        public async Task<AppendResult<DocumentRow>> DescribeAsync(LoadedClaim loaded, string resourceRef, DateTimeOffset now, CancellationToken ct)
        {
            var snapshot = defaults.Current;
            var row = await readModel.GetDocumentAsync(loaded.Claim.Id, Guid.Parse(resourceRef), ct);
            var evaluation = FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets[loaded.Claim.Market]), snapshot);
            var flags = await flagFacts.GetFlagsAsync(loaded.Claim.Id, evaluation, ct);
            return new AppendResult<DocumentRow>(row, flags);
        }
    }
}
