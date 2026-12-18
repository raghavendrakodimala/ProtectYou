namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// The names of the named rate-limit policies (LLD-H54 H54-4 "Policy names"). Each <c>/api</c> endpoint task names exactly
/// one of them with <c>.RequireRateLimiting(RateLimitPolicies.…)</c>.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>E01 (sign-in): token bucket, one constant partition.</summary>
    public const string SignIn = "sign-in";

    /// <summary>State-changing commands: token bucket per signed-in user id.</summary>
    public const string Commands = "commands";

    /// <summary>Uploads (E38–E40): concurrency per signed-in user id.</summary>
    public const string Uploads = "uploads";

    /// <summary>Reads: token bucket per signed-in user id.</summary>
    public const string Reads = "reads";

    /// <summary>The <c>/api</c> fallback: token bucket, one constant partition separate from <see cref="SignIn"/>.</summary>
    public const string NotFound = "not-found";

    /// <summary>The policy name logged when an endpoint carries no policy (only the global cap can refuse it).</summary>
    public const string None = "none";
}
