using System.Globalization;
using ProtectYou.Api.Common.Logging;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// CP-9: maps a <see cref="CommandOutcome{TResponse}"/> to a typed result: 200 or 201 with <c>ETag</c> and
/// <c>Cache-Control: no-store</c>, or <c>ProblemDetails</c> through <see cref="ProblemDetailsMapper"/>. Every refusal is a
/// <see cref="DomainError"/>, never a literal. Unknown exceptions are not caught here (the global handler answers 500).
/// </summary>
public static class CommandResults
{
    /// <summary>The <c>Cache-Control</c> value of a command response.</summary>
    public const string NoStore = "no-store";

    /// <summary>
    /// Maps the outcome and writes the one <see cref="CommandLog.CommandOutcome"/> line (2000), then
    /// <see cref="CommandLog.ReplayDetail"/> (2002) for a replay and <see cref="CommandLog.StaleAfterRecheck"/> (2001) for the
    /// CP-8 stale result.
    /// </summary>
    /// <param name="outcome">The pipeline result.</param>
    /// <param name="context">The request.</param>
    /// <param name="mapper">The error mapper.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="command">The command name, for the log.</param>
    /// <param name="envelope">The envelope the pipeline ran with (claim number and expected version, for the log).</param>
    /// <param name="locationFor">The <c>Location</c> of a created resource, or null when the command creates none.</param>
    /// <returns>The result.</returns>
    /// <exception cref="InvalidOperationException">A 201 with a resource but no <paramref name="locationFor"/>.</exception>
    public static IResult Map<TResponse>(
        CommandOutcome<TResponse> outcome,
        HttpContext context,
        ProblemDetailsMapper mapper,
        ILogger logger,
        string command,
        CommandEnvelope envelope,
        Func<CreatedResource, string>? locationFor = null)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(envelope);

        var claimNumber = envelope.ClaimNumber.Value;
        var expected = envelope.ExpectedVersion ?? 0;
        switch (outcome)
        {
            case CommandOutcome<TResponse>.Completed completed:
                var created = completed.Status == StatusCodes.Status201Created && completed.Resource is not null;
                if (created && locationFor is null)
                {
                    throw new InvalidOperationException("A command that creates a resource must supply its Location.");
                }

                context.Response.Headers.ETag = string.Create(CultureInfo.InvariantCulture, $"\"{completed.Version}\"");
                context.Response.Headers.CacheControl = NoStore;
                var completion = completed.Completion.ToString();
                CommandLog.CommandOutcome(logger, command, claimNumber, completion, string.Empty, completed.Version);
                if (completed.Completion == CommandCompletion.Replayed)
                {
                    CommandLog.ReplayDetail(logger, command, claimNumber, completed.Status);
                }

                return created
                    ? TypedResults.Created(locationFor!(completed.Resource!), completed.Response)
                    : TypedResults.Json(completed.Response, statusCode: completed.Status);
            case CommandOutcome<TResponse>.Refused refused:
                var conflict = IsConflict(refused.Error);
                var version = conflict ? refused.RecheckedVersion ?? CurrentVersionDetail(refused.Error) ?? expected : expected;
                CommandLog.CommandOutcome(
                    logger, command, claimNumber, conflict ? "Conflict" : "Refused", refused.Error.Code, version);
                if (refused.RecheckedVersion is { } rechecked)
                {
                    CommandLog.StaleAfterRecheck(logger, command, claimNumber, expected, rechecked);
                }

                return Problem(refused.Error, context, mapper);
            case CommandOutcome<TResponse>.KeyReused:
                CommandLog.CommandOutcome(
                    logger, command, claimNumber, "Refused", ApiErrors.IdempotencyKeyReusedCode, expected);
                return Problem(ApiErrors.IdempotencyKeyReused(), context, mapper);
            default:
                throw new InvalidOperationException("Unknown command outcome.");
        }
    }

    private static int? CurrentVersionDetail(DomainError error) =>
        error.Details.TryGetValue("currentVersion", out var value) && value is int current ? current : null;

    private static bool IsConflict(DomainError error) => error.Code == "STALE_VERSION";

    private static IResult Problem(DomainError error, HttpContext context, ProblemDetailsMapper mapper) =>
        TypedResults.Problem(mapper.ToProblem(error, context));
}
