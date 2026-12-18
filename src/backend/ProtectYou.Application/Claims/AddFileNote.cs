using System.Globalization;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>The input of <see cref="AddFileNote"/> (<c>FileNoteRequest</c>).</summary>
/// <param name="Text">The entered text; null counts as missing.</param>
public sealed record NewFileNote(string? Text);

/// <summary>
/// E37: adds a file note to a claim (FR-84, FR-85, DOM-51, DOM-53). An append: it runs through
/// <see cref="CommandPipeline.ExecuteAppendAsync{TAct, TResponse}"/> (CP-3, CP-4, CP-6, CP-7, CP-8; no CP-5), never bumps
/// the claim's version and is accepted from any adjuster on a claim in any status (INV-04, INV-05). Scoped.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="readModel">The read model (the note with its author).</param>
/// <param name="flags">The flag query (the claim's current flags).</param>
/// <param name="defaults">The business defaults (the claim's market, for the business today).</param>
public sealed class AddFileNote(
    CommandPipeline pipeline,
    IClaimReadModel readModel,
    IFlagFactsQuery flags,
    IBusinessDefaults defaults)
{
    /// <summary>Runs the append.</summary>
    /// <param name="envelope">The envelope (no expected version).</param>
    /// <param name="input">The note.</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>The outcome; <c>Completed</c> carries 201.</returns>
    public Task<CommandOutcome<AppendResult<FileNoteRow>>> ExecuteAsync(
        CommandEnvelope envelope,
        NewFileNote input,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(input);

        return pipeline.ExecuteAppendAsync(envelope, new Steps(input, readModel, flags, defaults), ct);
    }

    private sealed class Steps(NewFileNote input, IClaimReadModel readModel, IFlagFactsQuery flags, IBusinessDefaults defaults)
        : IAppendCommandSteps<FileNote, AppendResult<FileNoteRow>>
    {
        public IdempotencyResourceType ResourceType => IdempotencyResourceType.FileNote;

        public Result<FileNote> Act(LoadedClaim loaded, Actor actor, CommandContext ctx) =>
            FileNote.Create(loaded.Claim.Id, actor, input.Text, ctx);

        public string Stage(FileNote act, IUnitOfWork unitOfWork, Actor actor, CommandContext ctx)
        {
            unitOfWork.Add(act);
            unitOfWork.Add(AuditEventFactory.FileNoteAdded(act, actor, ctx));
            return act.Id.ToString("D", CultureInfo.InvariantCulture);
        }

        public async Task<AppendResult<FileNoteRow>> DescribeAsync(
            LoadedClaim loaded, string resourceRef, DateTimeOffset now, CancellationToken ct)
        {
            var claim = loaded.Claim;
            var noteId = Guid.ParseExact(resourceRef, "D");
            var item = await readModel.GetFileNoteAsync(claim.Id, noteId, ct);
            var snapshot = defaults.Current;
            var context = FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets[claim.Market]), snapshot);
            return new AppendResult<FileNoteRow>(item, await flags.GetFlagsAsync(claim.Id, context, ct));
        }
    }
}
