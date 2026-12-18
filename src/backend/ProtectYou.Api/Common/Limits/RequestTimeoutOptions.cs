using Microsoft.Extensions.Options;
using ProtectYou.Api.Common.Text;

namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// The <c>RequestTimeouts</c> configuration section (LLD-H54 H54-4 "Timeouts"; HLD-6.16 item 4; S54-08): the time limit,
/// in whole seconds, of the three named policies. Every value must be a positive whole number.
/// </summary>
public sealed class RequestTimeoutOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "RequestTimeouts";

    /// <summary>The <c>default</c> policy (the <c>/api</c> group).</summary>
    public int DefaultSeconds { get; set; }

    /// <summary>The <c>uploads</c> policy.</summary>
    public int UploadSeconds { get; set; }

    /// <summary>The <c>download</c> policy.</summary>
    public int DownloadSeconds { get; set; }

    /// <summary>Reads the section strictly (see <see cref="RateLimitingOptions.Read"/>): a bad value reads as 0.</summary>
    /// <param name="section">The <c>RequestTimeouts</c> section.</param>
    /// <returns>The options.</returns>
    public static RequestTimeoutOptions Read(Microsoft.Extensions.Configuration.IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);

        return new RequestTimeoutOptions
        {
            DefaultSeconds = RateLimitingOptions.ReadPositive(section, nameof(DefaultSeconds)),
            UploadSeconds = RateLimitingOptions.ReadPositive(section, nameof(UploadSeconds)),
            DownloadSeconds = RateLimitingOptions.ReadPositive(section, nameof(DownloadSeconds)),
        };
    }
}

/// <summary>Refuses start when any <c>RequestTimeouts</c> value is not a positive whole number (<c>Startup.SettingInvalid</c>, setting name only).</summary>
public sealed class RequestTimeoutOptionsValidator : IValidateOptions<RequestTimeoutOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, RequestTimeoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        List<string> failures = [];
        Positive(failures, nameof(options.DefaultSeconds), options.DefaultSeconds);
        Positive(failures, nameof(options.UploadSeconds), options.UploadSeconds);
        Positive(failures, nameof(options.DownloadSeconds), options.DownloadSeconds);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Positive(List<string> failures, string key, int value)
    {
        if (value <= 0)
        {
            failures.Add(StartupText.Format(
                StartupMessageKeys.SettingInvalid, ("setting", $"{RequestTimeoutOptions.SectionName}:{key}")));
        }
    }
}
