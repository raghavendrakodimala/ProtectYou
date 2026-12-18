using System.Globalization;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common.Text;

namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// The <c>RateLimiting</c> configuration section (LLD-H54 H54-4 "Options"; HLD-6.16 item 1). There is no queue option, no
/// on/off switch and no exemption: every limiter is built with <c>QueueLimit = 0</c> in code (S54-01). Every value must
/// be a positive whole number; <see cref="RateLimitingOptionsValidator"/> refuses start otherwise.
/// </summary>
public sealed class RateLimitingOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "RateLimiting";

    /// <summary>E01 (<c>sign-in</c>).</summary>
    public TokenBucketSettings SignIn { get; set; } = new();

    /// <summary>State-changing commands (<c>commands</c>).</summary>
    public TokenBucketSettings Commands { get; set; } = new();

    /// <summary>Reads (<c>reads</c>).</summary>
    public TokenBucketSettings Reads { get; set; } = new();

    /// <summary>The <c>/api</c> fallback (<c>not-found</c>).</summary>
    public TokenBucketSettings NotFound { get; set; } = new();

    /// <summary>Uploads (<c>uploads</c>): concurrent requests per user.</summary>
    public ConcurrencySettings Uploads { get; set; } = new();

    /// <summary>The global cap: concurrent requests across the host.</summary>
    public ConcurrencySettings Global { get; set; } = new();

    /// <summary>
    /// Reads the section strictly: a missing, zero, negative or non-whole value reads as 0, which the validator refuses
    /// (so a malformed value never reaches the binder's conversion exception, and no built-in default exists).
    /// </summary>
    /// <param name="section">The <c>RateLimiting</c> section.</param>
    /// <returns>The options.</returns>
    public static RateLimitingOptions Read(Microsoft.Extensions.Configuration.IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);

        return new RateLimitingOptions
        {
            SignIn = TokenBucketSettings.Read(section.GetSection(nameof(SignIn))),
            Commands = TokenBucketSettings.Read(section.GetSection(nameof(Commands))),
            Reads = TokenBucketSettings.Read(section.GetSection(nameof(Reads))),
            NotFound = TokenBucketSettings.Read(section.GetSection(nameof(NotFound))),
            Uploads = ConcurrencySettings.Read(section.GetSection(nameof(Uploads))),
            Global = ConcurrencySettings.Read(section.GetSection(nameof(Global))),
        };
    }

    /// <summary>The strict whole-number reader shared by the limits options.</summary>
    /// <param name="section">The section holding the value.</param>
    /// <param name="name">The value's key.</param>
    /// <returns>The value when it is a positive whole number, else 0.</returns>
    internal static int ReadPositive(Microsoft.Extensions.Configuration.IConfiguration section, string name) =>
        int.TryParse(section[name], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
}

/// <summary>A token-bucket limit: the bucket size, the tokens added per period and the period in seconds.</summary>
public sealed class TokenBucketSettings
{
    /// <summary>The bucket size.</summary>
    public int TokenLimit { get; set; }

    /// <summary>The tokens added each period.</summary>
    public int TokensPerPeriod { get; set; }

    /// <summary>The period, in whole seconds.</summary>
    public int ReplenishmentPeriodSeconds { get; set; }

    internal static TokenBucketSettings Read(Microsoft.Extensions.Configuration.IConfiguration section) => new()
    {
        TokenLimit = RateLimitingOptions.ReadPositive(section, nameof(TokenLimit)),
        TokensPerPeriod = RateLimitingOptions.ReadPositive(section, nameof(TokensPerPeriod)),
        ReplenishmentPeriodSeconds = RateLimitingOptions.ReadPositive(section, nameof(ReplenishmentPeriodSeconds)),
    };
}

/// <summary>A concurrency limit: the number of requests that may run at once.</summary>
public sealed class ConcurrencySettings
{
    /// <summary>The permits.</summary>
    public int PermitLimit { get; set; }

    internal static ConcurrencySettings Read(Microsoft.Extensions.Configuration.IConfiguration section) => new()
    {
        PermitLimit = RateLimitingOptions.ReadPositive(section, nameof(PermitLimit)),
    };
}

/// <summary>
/// Refuses start (exit code 1 through the options-validation failure, as the other start-up checks) when any
/// <c>RateLimiting</c> value is not a positive whole number; each failure is <c>Startup.SettingInvalid</c> naming the
/// setting only, never a value (LLD-H54 H54-4 "Options").
/// </summary>
public sealed class RateLimitingOptionsValidator : IValidateOptions<RateLimitingOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, RateLimitingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        List<string> failures = [];
        Check(failures, nameof(options.SignIn), options.SignIn);
        Check(failures, nameof(options.Commands), options.Commands);
        Check(failures, nameof(options.Reads), options.Reads);
        Check(failures, nameof(options.NotFound), options.NotFound);
        Positive(failures, $"{nameof(options.Uploads)}:{nameof(options.Uploads.PermitLimit)}", options.Uploads.PermitLimit);
        Positive(failures, $"{nameof(options.Global)}:{nameof(options.Global.PermitLimit)}", options.Global.PermitLimit);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Check(List<string> failures, string key, TokenBucketSettings settings)
    {
        Positive(failures, $"{key}:{nameof(settings.TokenLimit)}", settings.TokenLimit);
        Positive(failures, $"{key}:{nameof(settings.TokensPerPeriod)}", settings.TokensPerPeriod);
        Positive(failures, $"{key}:{nameof(settings.ReplenishmentPeriodSeconds)}", settings.ReplenishmentPeriodSeconds);
    }

    private static void Positive(List<string> failures, string key, int value)
    {
        if (value <= 0)
        {
            failures.Add(StartupText.Format(
                StartupMessageKeys.SettingInvalid, ("setting", $"{RateLimitingOptions.SectionName}:{key}")));
        }
    }
}
