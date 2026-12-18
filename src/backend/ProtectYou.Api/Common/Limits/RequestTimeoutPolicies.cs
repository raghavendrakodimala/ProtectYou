namespace ProtectYou.Api.Common.Limits;

/// <summary>The names of the named request-timeout policies (LLD-H54 H54-4 "Timeouts"); there is no default policy (R8-12).</summary>
public static class RequestTimeoutPolicies
{
    /// <summary>The policy of the whole <c>/api</c> group (<see cref="RequestTimeoutOptions.DefaultSeconds"/>).</summary>
    public const string Default = "default";

    /// <summary>E38–E40 (<see cref="RequestTimeoutOptions.UploadSeconds"/>).</summary>
    public const string Uploads = "uploads";

    /// <summary>E16 (<see cref="RequestTimeoutOptions.DownloadSeconds"/>).</summary>
    public const string Download = "download";
}
