using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Common;

/// <summary>The "load", "act" and "describe" steps of a versioned command (design.md "Pipeline signatures (G-1)").</summary>
/// <typeparam name="TPrepared">What the extra reads return.</typeparam>
/// <typeparam name="TResponse">The response.</typeparam>
public interface IVersionedCommandSteps<TPrepared, TResponse>
{
    /// <summary>"Load": extra reads before the domain call, with the request token.</summary>
    Task<Result<TPrepared>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct);

    /// <summary>"Act": one aggregate call; a null event is a no change outcome (LD-09).</summary>
    Result<ClaimDomainEvent?> Act(LoadedClaim loaded, TPrepared prepared, Actor actor, CommandContext ctx);

    /// <summary>"Describe": the response from current state.</summary>
    Task<TResponse> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct);

    /// <summary>The resource a command creates (RequestPayment only): 201 with a location.</summary>
    CreatedResource? Created(LoadedClaim loaded, ClaimDomainEvent domainEvent) => null;

    /// <summary>The payment number of the CP-5 own-send variant (SendPayment only).</summary>
    int? OwnSendPaymentNumber => null;

    /// <summary>A check inside the transaction (CloseClaim only); a returned error rolls back and refuses.</summary>
    Task<DomainError?> WithinTransactionAsync(
        LoadedClaim loaded,
        TPrepared prepared,
        ClaimDomainEvent domainEvent,
        Actor actor,
        CommandContext ctx,
        CancellationToken ct) => Task.FromResult<DomainError?>(null);
}
