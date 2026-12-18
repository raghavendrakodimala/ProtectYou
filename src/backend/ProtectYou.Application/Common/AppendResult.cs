using ProtectYou.Domain.Claims.Flags;

namespace ProtectYou.Application.Common;

/// <summary>
/// What an append returns: the created item and the claim's current flags (design.md "Read-port signatures (G-2)"). The
/// Api maps it to <c>AppendResponse&lt;T&gt;</c>. Owned by T7.01.
/// </summary>
/// <typeparam name="TItem">The read record of the created item.</typeparam>
/// <param name="Item">The created item.</param>
/// <param name="Flags">The flags that hold now.</param>
public sealed record AppendResult<TItem>(TItem Item, IReadOnlyList<NeedsAttentionFlag> Flags);
