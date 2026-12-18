using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Common;

/// <summary>The steps of an append command: file notes, messages, documents (design.md "Pipeline signatures (G-1)").</summary>
/// <typeparam name="TAct">What the domain create returns.</typeparam>
/// <typeparam name="TResponse">The response.</typeparam>
public interface IAppendCommandSteps<TAct, TResponse>
{
    /// <summary>The type of the created row.</summary>
    IdempotencyResourceType ResourceType { get; }

    /// <summary>"Act": the domain create.</summary>
    Result<TAct> Act(LoadedClaim loaded, Actor actor, CommandContext ctx);

    /// <summary>Inside the transaction: adds the rows and audit events; returns the resource reference.</summary>
    string Stage(TAct act, IUnitOfWork unitOfWork, Actor actor, CommandContext ctx);

    /// <summary>"Describe": the item plus current flags.</summary>
    Task<TResponse> DescribeAsync(LoadedClaim loaded, string resourceRef, DateTimeOffset now, CancellationToken ct);

    /// <summary>The storage keys of the files this request wrote (uploads only, SQ-09).</summary>
    IReadOnlyList<string> WrittenStorageKeys => [];
}
