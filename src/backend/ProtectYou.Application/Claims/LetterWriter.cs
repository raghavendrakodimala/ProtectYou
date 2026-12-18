using ProtectYou.Application.Common;
using ProtectYou.Application.Communications;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Application.Claims;

/// <summary>
/// Writes the letters of one command's event, or the <see cref="AuditEventType.NotificationFailed"/> events that replace
/// them (LLD-2.9 step 2, CP-7, SQ-02, INV-40, DOM-75…DOM-78, FR-86…FR-93). Called inside the command's transaction,
/// right after the trigger's audit event was added.
/// </summary>
/// <param name="composer">The Domain letter content rules.</param>
/// <param name="renderer">The letter wording port.</param>
/// <param name="defaults">The business defaults (configured notification triggers).</param>
/// <param name="unitOfWork">The command's unit of work, which tracks the new rows.</param>
/// <remarks>
/// <list type="number">
/// <item>No <see cref="ClaimDomainEvent.Letter"/>, or a trigger that is not in the configured
/// <c>NotificationTriggers</c> (read from <see cref="IBusinessDefaults"/>, TA-10): nothing is written (INV-40).</item>
/// <item><see cref="ILetterComposer.Compose"/>, then <see cref="ILetterRenderer.Render"/> for <b>every</b> draft, then
/// one <see cref="Letter"/> per draft, added only when every render succeeded (the drafts of one event fail together,
/// R7.1-8).</item>
/// <item>A render failure (any exception, R7.2-2): no letter of the event; one <c>NotificationFailed</c> per draft,
/// summary {<c>triggerEventType</c>, <c>letterTemplateKey</c>, <c>recipientType</c>} (LLD-2.10, R7.4-1).</item>
/// <item>A <c>Compose</c> failure: exactly one <c>NotificationFailed</c>, summary {<c>triggerEventType</c>}.</item>
/// </list>
/// A <c>NotificationFailed</c> has no actor (LD-14), no version and no link, and is related to the trigger's audit event
/// (<c>related_event_id</c>, LD-16), so it is inserted after it. The command still commits (DOM-78, FR-93). No logging
/// here: Application cannot reference logging (T0.04); the renderer logs before it throws (R1-11), and a
/// <c>Compose</c> failure is recorded by the audit event alone.
/// </remarks>
public sealed class LetterWriter(
    ILetterComposer composer,
    ILetterRenderer renderer,
    IBusinessDefaults defaults,
    IUnitOfWork unitOfWork)
{
    private readonly ILetterComposer composer = composer ?? throw new ArgumentNullException(nameof(composer));
    private readonly ILetterRenderer renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
    private readonly IBusinessDefaults defaults = defaults ?? throw new ArgumentNullException(nameof(defaults));
    private readonly IUnitOfWork unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));

    /// <summary>
    /// Adds the letters of <paramref name="domainEvent"/>, or the <c>NotificationFailed</c> events that replace them, to the
    /// open unit of work (SQ-02 <c>Write(event, auditEventId)</c>).
    /// </summary>
    /// <param name="domainEvent">The event the command returned; its <see cref="ClaimDomainEvent.Letter"/> holds the facts.</param>
    /// <param name="triggerEvent">
    /// The audit event built from <paramref name="domainEvent"/> by <c>AuditEventFactory.ForClaimEvent</c>: its id is each
    /// letter's <c>TriggerAuditEventId</c> and each failure's <c>related_event_id</c>, its claim and type are copied.
    /// </param>
    /// <param name="ctx">The command's context (instant, currencies).</param>
    /// <exception cref="ArgumentException"><paramref name="triggerEvent"/> is not the audit event of <paramref name="domainEvent"/>.</exception>
    /// <exception cref="InvalidOperationException">No unit-of-work transaction is open.</exception>
    public void Write(ClaimDomainEvent domainEvent, AuditEvent triggerEvent, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        ArgumentNullException.ThrowIfNull(triggerEvent);
        ArgumentNullException.ThrowIfNull(ctx);

        if (triggerEvent.Id != domainEvent.AuditEventId || triggerEvent.Type != domainEvent.Type)
        {
            throw new ArgumentException("The trigger audit event is not the audit event of the domain event.", nameof(triggerEvent));
        }

        if (domainEvent.Letter is not { } facts || !defaults.Current.NotificationTriggers.Contains(facts.Trigger))
        {
            return;
        }

        IReadOnlyList<LetterDraft> drafts;
        try
        {
            drafts = composer.Compose(facts);
        }
        catch (Exception)
        {
            // A Domain programming error: no drafts exist, so one failure names the trigger only (R7.4-1).
            unitOfWork.Add(NotificationFailed(triggerEvent, draft: null, ctx));
            return;
        }

        var rendered = new List<(LetterDraft Draft, RenderedLetter Text)>(drafts.Count);
        try
        {
            foreach (var draft in drafts)
            {
                rendered.Add((draft, renderer.Render(draft)));
            }
        }
        catch (Exception)
        {
            // The drafts of one event fail together (R7.1-8): no letter, one failure per draft.
            foreach (var draft in drafts)
            {
                unitOfWork.Add(NotificationFailed(triggerEvent, draft, ctx));
            }

            return;
        }

        foreach (var (draft, text) in rendered)
        {
            unitOfWork.Add(Letter.Create(triggerEvent.ClaimId, triggerEvent.Id, draft, text.Subject, text.Body, ctx));
        }
    }

    /// <summary>
    /// One <see cref="AuditEventType.NotificationFailed"/> event (LLD-2.10 row, LD-14, LD-16): no actor, no version, no
    /// link, related to the trigger; summary {<c>triggerEventType</c>} plus, when a draft existed,
    /// {<c>letterTemplateKey</c>, <c>recipientType</c>} (R7.4-1), built with one builder over the context's currencies
    /// (A-T2.04).
    /// </summary>
    private static AuditEvent NotificationFailed(AuditEvent triggerEvent, LetterDraft? draft, CommandContext ctx)
    {
        var builder = new AuditSummaryBuilder(ctx.Defaults.Currencies).Code(AuditFields.TriggerEventType, triggerEvent.Type);
        if (draft is not null)
        {
            builder.Code(AuditFields.LetterTemplateKey, draft.TemplateKey).Code(AuditFields.RecipientType, draft.RecipientType);
        }

        return AuditEvent.Create(
            Guid.CreateVersion7(ctx.Now),
            triggerEvent.ClaimId,
            AuditEventType.NotificationFailed,
            actorId: null,
            ctx.Now,
            claimVersion: null,
            builder.Build(),
            reason: null,
            link: null,
            relatedEventId: triggerEvent.Id);
    }
}
