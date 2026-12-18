using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Application.Documents;
using ProtectYou.Application.Identity;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Communications;

/// <summary>One file of a message upload as it streams in (E38, E39). A P4 data carrier.</summary>
/// <param name="Type">The document type of this file (the matching <c>documentTypes[]</c> field).</param>
/// <param name="FileName">The file name as uploaded; normalised when filed (SEC-08).</param>
/// <param name="Content">The file's content as it streams in; read once by the use case.</param>
public sealed record IncomingFile(DocumentType Type, string? FileName, Stream Content);

/// <summary>What the Api hands <see cref="SendRepairerMessage"/> and <see cref="LogRepairerReply"/> (E38, E39). A P4 data carrier.</summary>
/// <param name="ClaimNumber">The bound route value, normalized.</param>
/// <param name="IdempotencyKey">The <c>IdempotencyKeyBinder</c> result (CP-2).</param>
/// <param name="Method">The HTTP method (fingerprint head).</param>
/// <param name="RoutePattern">The endpoint's route pattern text (fingerprint head).</param>
/// <param name="RepairerId">The submitted <c>repairerId</c>.</param>
/// <param name="Text">The submitted <c>text</c>.</param>
/// <param name="ConfirmedClaimNumber">The <c>confirmedClaimNumber</c> field as received; null when the request sent none (allowed only without files).</param>
/// <param name="DocumentTypes">The <c>documentTypes[]</c> values, one per file; their count is the file count.</param>
/// <param name="Files">The files in submitted order; read lazily, once. Empty when the message has no files.</param>
public sealed record RepairerMessageInput(
    ClaimNumber ClaimNumber,
    string IdempotencyKey,
    string Method,
    string RoutePattern,
    Guid RepairerId,
    string Text,
    string? ConfirmedClaimNumber,
    IReadOnlyList<DocumentType> DocumentTypes,
    IAsyncEnumerable<IncomingFile> Files);

/// <summary>A message with the documents filed for it: the append "act" result of E38 and E39.</summary>
/// <param name="Message">The message, attachments set.</param>
/// <param name="Documents">The documents, in upload order.</param>
internal sealed record MessageWithDocuments(Message Message, IReadOnlyList<DocumentRecord> Documents);

/// <summary>
/// The shared flow of E38 and E39 (SQ-09 note; INV-46; task T7.05). In this order: load the claim;
/// <see cref="Message.CheckAttachmentCount"/>; the confirmation check when files come; resolve the repairer (a vendor or
/// an unknown id is refused); <see cref="Message.CreateOutbound"/> or <see cref="Message.LogInbound"/>; the key lookup (a
/// known key streams the files to their hashes only); a new key files every file (nothing is written before the checks
/// above); then <see cref="CommandPipeline.ExecuteAppendAsync"/>, where <see cref="DocumentRecord.Create"/> and
/// <see cref="Message.AttachDocuments"/> run and everything commits once. On every refusal or failure every file written
/// for the request is deleted.
/// </summary>
/// <param name="direction">The direction of the message.</param>
/// <param name="currentActor">The signed-in staff member.</param>
/// <param name="claims">The claim store (the header load).</param>
/// <param name="idempotency">The idempotency store (the key lookup).</param>
/// <param name="reference">The reference data (repairer and vendor lookup).</param>
/// <param name="filing">Hashes and files the content, and deletes it on failure.</param>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="readModel">The message read (the describe step).</param>
/// <param name="flagFacts">The flags read (the describe step).</param>
/// <param name="defaults">The business defaults.</param>
/// <param name="time">The clock.</param>
public abstract class RepairerMessageUseCase(
    MessageDirection direction,
    ICurrentActor currentActor,
    IClaimStore claims,
    IIdempotencyStore idempotency,
    IReferenceData reference,
    DocumentFiling filing,
    CommandPipeline pipeline,
    IClaimReadModel readModel,
    IFlagFactsQuery flagFacts,
    IBusinessDefaults defaults,
    TimeProvider time)
{
    private const string ClaimNumberRouteKey = "claimNumber";

    /// <summary>Sends or logs the message, or replays or refuses it.</summary>
    /// <param name="input">The request.</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The outcome: 201 with the message and flags, a refusal, or a reused key.</returns>
    public async Task<CommandOutcome<AppendResult<MessageRow>>> ExecuteAsync(RepairerMessageInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);

        var actor = currentActor.Actor;
        var snapshot = defaults.Current;

        var loaded = await claims.LoadAsync(input.ClaimNumber, ct);
        if (loaded is null)
        {
            return Refused(DomainErrors.ClaimNotFound(input.ClaimNumber));
        }

        var claim = loaded.Claim;
        var count = input.DocumentTypes.Count;
        if (Message.CheckAttachmentCount(actor, count, snapshot) is { } countRefusal)
        {
            return Refused(countRefusal);
        }

        if (count > 0 && DocumentRecord.CheckUpload(claim.Number, input.ConfirmedClaimNumber, actor) is { } confirmRefusal)
        {
            return Refused(confirmRefusal);
        }

        // The recipient is resolved before the first file write (INV-46, SAR-1-09 b).
        var repairer = await ResolveRepairerAsync(claim.Market, input.RepairerId, ct);
        if (!repairer.IsSuccess)
        {
            return Refused(repairer.Error);
        }

        var now = time.GetUtcNow();
        var early = new CommandContext(now, BusinessCalendar.Today(now, snapshot.Markets[claim.Market]), snapshot);
        var created = direction == MessageDirection.Outbound
            ? Message.CreateOutbound(claim.Id, claim.Market, repairer.Value, input.Text, actor, early)
            : Message.LogInbound(claim.Id, claim.Market, repairer.Value, input.Text, actor, early);
        if (!created.IsSuccess)
        {
            return Refused(created.Error);
        }

        var written = new List<FiledFile>();
        try
        {
            var hashes = new List<string>();
            var known = await idempotency.FindAsync(actor.UserId, input.IdempotencyKey, ct) is not null;
            await foreach (var file in input.Files.WithCancellation(ct))
            {
                if (known)
                {
                    hashes.Add(await filing.HashOnlyAsync(file.Content, ct));
                    continue;
                }

                var filed = await filing.FileAsync(file.Content, file.FileName, ct);
                if (!filed.IsSuccess)
                {
                    filing.Discard(written.Select(static f => f.Facts.StorageKey));
                    return Refused(filed.Error);
                }

                written.Add(filed.Value);
                hashes.Add(filed.Value.Sha256);
            }

            var outcome = await RunAsync(input, hashes, created.Value, known ? [] : written, ct);
            return outcome;
        }
        catch
        {
            // The pipeline discards on every path it controls; a throw before it started must not leave a file.
            filing.Discard(written.Select(static f => f.Facts.StorageKey));
            throw;
        }
    }

    private static CommandOutcome<AppendResult<MessageRow>> Refused(DomainError error) =>
        new CommandOutcome<AppendResult<MessageRow>>.Refused(error);

    private async Task<Result<Repairer>> ResolveRepairerAsync(MarketCode market, Guid id, CancellationToken ct)
    {
        if (await reference.FindPartnerAsync(PayeeType.Repairer, id, ct) is { } partner)
        {
            // The message uses only the repairer's id and market; the type is not read from the thread owner.
            return Result<Repairer>.Success(Repairer.Create(partner.Id, partner.Name, RepairerType.MotorRepairer, partner.Market));
        }

        return Result<Repairer>.Failure(
            await reference.FindPartnerAsync(PayeeType.Vendor, id, ct) is not null
                ? DomainErrors.RecipientNotAllowedVendor(market)
                : DomainErrors.RecipientNotAllowed(market));
    }

    private Task<CommandOutcome<AppendResult<MessageRow>>> RunAsync(
        RepairerMessageInput input, IReadOnlyList<string> fileHashes, Message message, IReadOnlyList<FiledFile> written, CancellationToken ct)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("repairerId", input.RepairerId.ToString("D")),
            new("text", input.Text),
        ];
        if (input.ConfirmedClaimNumber is not null)
        {
            fields.Add(new("confirmedClaimNumber", input.ConfirmedClaimNumber));
        }

        fields.AddRange(input.DocumentTypes.Select(static t => new KeyValuePair<string, string>("documentTypes[]", t.ToString())));

        var routeValues = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ClaimNumberRouteKey] = input.ClaimNumber.Value,
        };
        var envelope = new CommandEnvelope(
            input.ClaimNumber,
            input.IdempotencyKey,
            RequestFingerprint.ComputeMultipart(input.Method, input.RoutePattern, routeValues, fields, fileHashes),
            ExpectedVersion: null);
        return pipeline.ExecuteAppendAsync(
            envelope, new Steps(input, message, written, readModel, flagFacts, defaults), ct);
    }

    private sealed class Steps(
        RepairerMessageInput input,
        Message message,
        IReadOnlyList<FiledFile> written,
        IClaimReadModel readModel,
        IFlagFactsQuery flagFacts,
        IBusinessDefaults defaults) : IAppendCommandSteps<MessageWithDocuments, AppendResult<MessageRow>>
    {
        public IdempotencyResourceType ResourceType => IdempotencyResourceType.Message;

        public IReadOnlyList<string> WrittenStorageKeys => [.. written.Select(static f => f.Facts.StorageKey)];

        public Result<MessageWithDocuments> Act(LoadedClaim loaded, Actor actor, CommandContext ctx)
        {
            if (written.Count != input.DocumentTypes.Count)
            {
                throw new InvalidOperationException("The idempotency key was found before streaming, so no file was written to attach.");
            }

            var documents = new List<DocumentRecord>(written.Count);
            for (var i = 0; i < written.Count; i++)
            {
                var document = DocumentRecord.Create(
                    loaded.Claim.Id, loaded.Claim.Number, input.ConfirmedClaimNumber, input.DocumentTypes[i], written[i].Facts, actor, ctx);
                if (!document.IsSuccess)
                {
                    return Result<MessageWithDocuments>.Failure(document.Error);
                }

                documents.Add(document.Value);
            }

            if (documents.Count > 0)
            {
                message.AttachDocuments(documents, ctx.Defaults);
            }

            return Result<MessageWithDocuments>.Success(new MessageWithDocuments(message, documents));
        }

        // One action, one record (FR-109): documents attached through a message get no DocumentAttached event.
        public string Stage(MessageWithDocuments act, IUnitOfWork unitOfWork, Actor actor, CommandContext ctx)
        {
            ArgumentNullException.ThrowIfNull(act);
            ArgumentNullException.ThrowIfNull(unitOfWork);

            foreach (var document in act.Documents)
            {
                unitOfWork.Add(document);
            }

            unitOfWork.Add(act.Message);
            unitOfWork.Add(AuditEventFactory.RepairerMessage(act.Message, actor, ctx));
            return act.Message.Id.ToString();
        }

        public async Task<AppendResult<MessageRow>> DescribeAsync(LoadedClaim loaded, string resourceRef, DateTimeOffset now, CancellationToken ct)
        {
            var snapshot = defaults.Current;
            var row = await readModel.GetMessageAsync(loaded.Claim.Id, Guid.Parse(resourceRef), ct);
            var evaluation = FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets[loaded.Claim.Market]), snapshot);
            var flags = await flagFacts.GetFlagsAsync(loaded.Claim.Id, evaluation, ct);
            return new AppendResult<MessageRow>(row, flags);
        }
    }
}
