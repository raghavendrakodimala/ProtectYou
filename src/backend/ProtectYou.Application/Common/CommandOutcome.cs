using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Common;

/// <summary>How a <see cref="CommandOutcome{TResponse}.Completed"/> came about.</summary>
public enum CommandCompletion
{
    /// <summary>CP-7 committed a change.</summary>
    Committed,

    /// <summary>The domain decided there was nothing to change; nothing was stored.</summary>
    NoChange,

    /// <summary>A stored outcome was replayed (CP-3 or the CP-8 re-lookup).</summary>
    Replayed,
}

/// <summary>
/// The closed set of results of one command (CP-9; LLD-H54 P5). The Api maps it with a <c>switch</c> to a typed result.
/// </summary>
/// <typeparam name="TResponse">The response the command's describe step builds.</typeparam>
public abstract record CommandOutcome<TResponse>
{
    private CommandOutcome()
    {
    }

    /// <summary>The command completed, or its stored outcome was replayed.</summary>
    /// <param name="Response">The response, built from current state.</param>
    /// <param name="Status">200 or 201.</param>
    /// <param name="Version">The claim's current version (the <c>ETag</c>).</param>
    /// <param name="Resource">The created resource, or null.</param>
    /// <param name="Completion">How it completed (CP-9 logs it).</param>
    public sealed record Completed(TResponse Response, int Status, int Version, CreatedResource? Resource, CommandCompletion Completion)
        : CommandOutcome<TResponse>;

    /// <summary>The command was refused (a text-free domain error); nothing was stored.</summary>
    /// <param name="Error">The refusal.</param>
    /// <param name="RecheckedVersion">Set only on the CP-8 versioned stale result: the reloaded claim's version.</param>
    public sealed record Refused(DomainError Error, int? RecheckedVersion = null) : CommandOutcome<TResponse>;

    /// <summary>The idempotency key was already used with another request (422 <c>IDEMPOTENCY_KEY_REUSED</c>).</summary>
    public sealed record KeyReused : CommandOutcome<TResponse>;
}

/// <summary>The resource a command created (the <c>Location</c> and the stored resource reference).</summary>
/// <param name="Type">The resource type.</param>
/// <param name="Reference">The payment number, or the row id.</param>
public sealed record CreatedResource(IdempotencyResourceType Type, string Reference);

/// <summary><c>TPrepared</c> for a command with no extra load (P6).</summary>
public readonly record struct NoPreparation;
