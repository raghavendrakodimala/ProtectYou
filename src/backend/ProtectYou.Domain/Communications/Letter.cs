using ProtectYou.Domain.Claims;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// A letter sent through the simulated channel (LLD-2.3, LLD-2.9, DOM-75); append-only. Subject and body are
/// stored as rendered (LD-28). Persistence shape (T1.01, LD-15); factory <see cref="Create"/> (T2.13).
/// </summary>
public sealed class Letter
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Letter()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>The claim the letter belongs to.</summary>
    public Guid ClaimId { get; private set; }

    /// <summary>The audit event that triggered the letter.</summary>
    public Guid TriggerAuditEventId { get; private set; }

    /// <summary>Recipient type.</summary>
    public RecipientType RecipientType { get; private set; }

    /// <summary>Recipient identifier.</summary>
    public Guid RecipientId { get; private set; }

    /// <summary>Recipient name.</summary>
    public string RecipientName { get; private set; } = null!;

    /// <summary>Channel code.</summary>
    public LetterChannel Channel { get; private set; }

    /// <summary>Template key.</summary>
    public LetterTemplateKey TemplateKey { get; private set; }

    /// <summary>Rendered subject.</summary>
    public string Subject { get; private set; } = null!;

    /// <summary>Rendered body.</summary>
    public string Body { get; private set; } = null!;

    /// <summary>When the letter was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Status code.</summary>
    public LetterStatus Status { get; private set; }

    /// <summary>
    /// Creates the letter for one rendered draft (LLD-2.3, LLD-2.9 step 2, DOM-75, LD-28): channel
    /// <see cref="LetterChannel.EmailSimulated"/>, status <see cref="LetterStatus.SentSimulated"/>, id
    /// <c>Guid.CreateVersion7(ctx.Now)</c> (LD-04), created at the request's instant.
    /// </summary>
    /// <param name="claimId">The claim the letter belongs to.</param>
    /// <param name="triggerAuditEventId">The audit event of the command that triggered the letter.</param>
    /// <param name="draft">The draft from <see cref="ILetterComposer"/>.</param>
    /// <param name="subject">The rendered subject.</param>
    /// <param name="body">The rendered body.</param>
    /// <param name="ctx">The command context.</param>
    /// <exception cref="ArgumentNullException"><paramref name="draft"/>, <paramref name="subject"/>, <paramref name="body"/> or <paramref name="ctx"/> is null.</exception>
    public static Letter Create(
        Guid claimId,
        Guid triggerAuditEventId,
        LetterDraft draft,
        string subject,
        string body,
        CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(ctx);

        return new Letter
        {
            Id = Guid.CreateVersion7(ctx.Now),
            ClaimId = claimId,
            TriggerAuditEventId = triggerAuditEventId,
            RecipientType = draft.RecipientType,
            RecipientId = draft.RecipientId,
            RecipientName = draft.RecipientName,
            Channel = LetterChannel.EmailSimulated,
            TemplateKey = draft.TemplateKey,
            Subject = subject,
            Body = body,
            CreatedAt = ctx.Now,
            Status = LetterStatus.SentSimulated,
        };
    }
}
