using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A file note on a claim (LLD-2.2); append-only. Persistence shape (T1.02, LD-15); factory <see cref="Create"/>
/// (T2.15). A note does not change the claim: it is accepted in every claim status, closed included (INV-05).
/// </summary>
public sealed class FileNote
{
    /// <summary>Wire field name reported in a <c>TEXT_LENGTH_INVALID</c> refusal (<c>FileNoteRequest.Text</c>).</summary>
    private const string TextField = "text";

    /// <summary>For EF Core materialization only (LD-15).</summary>
    private FileNote()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>The claim the note belongs to.</summary>
    public Guid ClaimId { get; private set; }

    /// <summary>Note text.</summary>
    public string Text { get; private set; } = null!;

    /// <summary>The staff member who wrote the note.</summary>
    public Guid AuthorId { get; private set; }

    /// <summary>When the note was written.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Creates a file note (LLD-2.2, FR-84, DOM-53). Checks, in order: the actor is an adjuster (INV-04, SAR-1-15,
    /// <c>ROLE_NOT_PERMITTED</c>); the text is inside <see cref="BusinessDefaultsSnapshot.NoteText"/> (INV-37,
    /// <c>TEXT_LENGTH_INVALID</c> with field <c>text</c>). The id is <c>Guid.CreateVersion7(ctx.Now)</c> (LD-04) and the
    /// note is written at the request's instant. The claim's status is not checked: appends are allowed on a closed
    /// claim (INV-05).
    /// </summary>
    /// <param name="claimId">The claim the note belongs to.</param>
    /// <param name="actor">The signed-in staff member; the author.</param>
    /// <param name="text">The entered text; null counts as missing.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The note, or the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="actor"/> or <paramref name="ctx"/> is null.</exception>
    public static Result<FileNote> Create(Guid claimId, Actor actor, string? text, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!actor.IsAdjuster())
        {
            return Result<FileNote>.Failure(DomainErrors.RoleNotPermitted());
        }

        var bounded = BoundedText.Create(text, ctx.Defaults.NoteText, TextField);
        if (!bounded.IsSuccess)
        {
            return Result<FileNote>.Failure(bounded.Error);
        }

        return Result<FileNote>.Success(new FileNote
        {
            Id = Guid.CreateVersion7(ctx.Now),
            ClaimId = claimId,
            Text = bounded.Value.Value,
            AuthorId = actor.UserId,
            CreatedAt = ctx.Now,
        });
    }
}
