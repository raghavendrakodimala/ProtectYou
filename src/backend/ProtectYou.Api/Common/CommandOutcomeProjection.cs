using ProtectYou.Application.Common;

namespace ProtectYou.Api.Common;

/// <summary>CP-9: projects an Application command outcome onto its wire response.</summary>
public static class CommandOutcomeProjection
{
    /// <summary>Maps a completed response with <paramref name="map"/>; a refusal or a reused key passes through unchanged.</summary>
    /// <typeparam name="TIn">The Application response.</typeparam>
    /// <typeparam name="TOut">The wire response.</typeparam>
    /// <param name="outcome">The pipeline outcome.</param>
    /// <param name="map">Builds the wire response from the Application response.</param>
    /// <returns>The outcome carrying the wire response.</returns>
    /// <exception cref="InvalidOperationException">An outcome of an unknown kind.</exception>
    public static CommandOutcome<TOut> Project<TIn, TOut>(this CommandOutcome<TIn> outcome, Func<TIn, TOut> map) => outcome switch
    {
        CommandOutcome<TIn>.Completed completed => new CommandOutcome<TOut>.Completed(
            map(completed.Response), completed.Status, completed.Version, completed.Resource, completed.Completion),
        CommandOutcome<TIn>.Refused refused => new CommandOutcome<TOut>.Refused(refused.Error, refused.RecheckedVersion),
        CommandOutcome<TIn>.KeyReused => new CommandOutcome<TOut>.KeyReused(),
        _ => throw new InvalidOperationException("Unknown command outcome."),
    };
}
