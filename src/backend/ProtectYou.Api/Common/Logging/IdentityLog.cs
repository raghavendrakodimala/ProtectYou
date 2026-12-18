namespace ProtectYou.Api.Common.Logging;

/// <summary>
/// Source-generated log events of the sign-in outcome, event ids 7000–7999 (HLD-6.16 item 3, LLD-H54 H54-5 "Log
/// classes"; design.md "T3.05 blocker ruling" 1: an Api class, written by the E01 handler from the <c>SignIn</c>
/// result). S54-02: on success only the stored user id and stored user name; on failure only the outcome code. Never a
/// submitted value, password or token. Both <c>Information</c> (QH54-07).
/// </summary>
internal static partial class IdentityLog
{
    /// <summary>A sign-in succeeded (7000).</summary>
    /// <param name="logger">The logger of the identity endpoints.</param>
    /// <param name="userId">The stored user id.</param>
    /// <param name="userName">The <b>stored</b> sign-in name, never the submitted one.</param>
    [LoggerMessage(
        EventId = 7000,
        Level = LogLevel.Information,
        Message = "Sign-in succeeded for user {UserId} ({UserName})")]
    public static partial void SignInSucceeded(ILogger logger, Guid userId, string userName);

    /// <summary>A sign-in failed (7001); no submitted value is logged.</summary>
    /// <param name="logger">The logger of the identity endpoints.</param>
    /// <param name="outcome">The outcome code (always <c>SIGN_IN_FAILED</c>).</param>
    [LoggerMessage(
        EventId = 7001,
        Level = LogLevel.Information,
        Message = "Sign-in failed with outcome {Outcome}")]
    public static partial void SignInFailed(ILogger logger, string outcome);
}
