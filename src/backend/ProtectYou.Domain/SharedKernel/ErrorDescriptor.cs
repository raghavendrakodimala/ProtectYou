namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// One catalogue entry (LLD-2.1, LD-23, H52): a (code, variant) pair and the argument names its producer supplies.
/// The server resource tests read the catalogue to check that every entry has its resource text and that the
/// template's placeholders equal <see cref="ArgNames"/> (LLD-2.11, T-COMP, T-PH).
/// </summary>
/// <param name="Code">The stable <c>UPPER_SNAKE</c> code.</param>
/// <param name="Variant">Null, or the named variant.</param>
/// <param name="ArgNames">The argument names, in the order the producer supplies them.</param>
/// <param name="DisplayOnly">True for server-owned display text that is never a <c>ProblemDetails</c> (no title;
/// today only <c>RETRY_INDEMNITY_NOT_APPROVED</c>, LLD-2.1 r7.5, G3). Such an entry has no factory.</param>
public sealed record ErrorDescriptor(string Code, string? Variant, IReadOnlyList<string> ArgNames, bool DisplayOnly = false);
