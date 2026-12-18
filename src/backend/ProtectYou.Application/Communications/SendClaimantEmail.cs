using System.Globalization;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Communications;

/// <summary>The input of <see cref="SendClaimantEmail"/> (<c>ClaimantEmailRequest</c>).</summary>
/// <param name="Subject">The entered subject; null counts as missing.</param>
/// <param name="Text">The entered text; null counts as missing.</param>
public sealed record NewClaimantEmail(string? Subject, string? Text);

/// <summary>
/// E45 (S3): sends a manual email to the claimant, recorded as sent (simulated) (US-68; FR-142, FR-143; DOM-79). An append:
/// it runs through <see cref="CommandPipeline.ExecuteAppendAsync{TAct, TResponse}"/> (no <c>If-Match</c>, never bumps the
/// claim version) and is accepted from any adjuster on a claim in any status (INV-04, INV-05). It never creates a reply
/// owed: the message has no repairer and a claimant reply is not simulated. Scoped.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="readModel">The read model (the message with its author).</param>
/// <param name="flags">The flag query (the claim's current flags).</param>
/// <param name="defaults">The business defaults (the claim's market, for the business today).</param>
public sealed class SendClaimantEmail(
    CommandPipeline pipeline,
    IClaimReadModel readModel,
    IFlagFactsQuery flags,
    IBusinessDefaults defaults)
{
    /// <summary>Runs the append.</summary>
    /// <param name="envelope">The envelope (no expected version).</param>
    /// <param name="input">The email.</param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <returns>The outcome; <c>Completed</c> carries 201.</returns>
    public Task<CommandOutcome<AppendResult<MessageRow>>> ExecuteAsync(
        CommandEnvelope envelope,
        NewClaimantEmail input,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(input);

        return pipeline.ExecuteAppendAsync(envelope, new Steps(input, readModel, flags, defaults), ct);
    }

    private sealed class Steps(NewClaimantEmail input, IClaimReadModel readModel, IFlagFactsQuery flags, IBusinessDefaults defaults)
        : IAppendCommandSteps<Message, AppendResult<MessageRow>>
    {
        public IdempotencyResourceType ResourceType => IdempotencyResourceType.Message;

        public Result<Message> Act(LoadedClaim loaded, Actor actor, CommandContext ctx) =>
            Message.CreateClaimantEmail(loaded.Claim.Id, input.Subject, input.Text, actor, ctx);

        public string Stage(Message act, IUnitOfWork unitOfWork, Actor actor, CommandContext ctx)
        {
            unitOfWork.Add(act);
            unitOfWork.Add(AuditEventFactory.ClaimantEmailSent(act, actor, ctx));
            return act.Id.ToString("D", CultureInfo.InvariantCulture);
        }

        public async Task<AppendResult<MessageRow>> DescribeAsync(
            LoadedClaim loaded, string resourceRef, DateTimeOffset now, CancellationToken ct)
        {
            var claim = loaded.Claim;
            var messageId = Guid.ParseExact(resourceRef, "D");
            var item = await readModel.GetMessageAsync(claim.Id, messageId, ct);
            var snapshot = defaults.Current;
            var context = FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets[claim.Market]), snapshot);
            return new AppendResult<MessageRow>(item, await flags.GetFlagsAsync(claim.Id, context, ct));
        }
    }
}
