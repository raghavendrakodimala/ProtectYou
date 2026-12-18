using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ApiRequestTimeoutOptions = ProtectYou.Api.Common.Limits.RequestTimeoutOptions;

namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// Registers rate limiting and request timeouts (LLD-H54 H54-4; HLD-6.16 items 1 and 4): the typed options with
/// <c>ValidateOnStart</c>, the five named rate-limit policies, the global cap, <see cref="RateLimitRejection"/>, the three
/// named timeout policies (no default policy, R8-12), and <see cref="RateLimitWarningGate"/>. Every limiter is built with
/// <c>QueueLimit = 0</c> (S54-01): a request gets a permit at once or 429 at once.
/// </summary>
public static class LimitsRegistration
{
    /// <summary>Adds the limits services and options.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddApiLimits(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<RateLimitingOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                var read = RateLimitingOptions.Read(configuration.GetSection(RateLimitingOptions.SectionName));
                options.SignIn = read.SignIn;
                options.Commands = read.Commands;
                options.Reads = read.Reads;
                options.NotFound = read.NotFound;
                options.Uploads = read.Uploads;
                options.Global = read.Global;
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();

        services.AddOptions<ApiRequestTimeoutOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                var read = ApiRequestTimeoutOptions.Read(configuration.GetSection(ApiRequestTimeoutOptions.SectionName));
                options.DefaultSeconds = read.DefaultSeconds;
                options.UploadSeconds = read.UploadSeconds;
                options.DownloadSeconds = read.DownloadSeconds;
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ApiRequestTimeoutOptions>, RequestTimeoutOptionsValidator>();

        services.AddSingleton<RateLimitWarningGate>();

        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((options, limits) => ConfigureRateLimiter(options, limits.Value));

        services.AddRequestTimeouts(_ => { });
        services.AddOptions<Microsoft.AspNetCore.Http.Timeouts.RequestTimeoutOptions>()
            .Configure<IOptions<ApiRequestTimeoutOptions>>((options, timeouts) => ConfigureTimeouts(options, timeouts.Value));

        return services;
    }

    private static void ConfigureRateLimiter(RateLimiterOptions options, RateLimitingOptions limits)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = RateLimitRejection.OnRejectedAsync;

        TokenBucket(options, RateLimitPolicies.SignIn, limits.SignIn);
        TokenBucket(options, RateLimitPolicies.Commands, limits.Commands);
        TokenBucket(options, RateLimitPolicies.Reads, limits.Reads);
        TokenBucket(options, RateLimitPolicies.NotFound, limits.NotFound);

        var uploadPermits = limits.Uploads.PermitLimit;
        options.AddPolicy(RateLimitPolicies.Uploads, context =>
            RateLimitPartition.GetConcurrencyLimiter(
                RateLimitPartitionKeys.For(context, RateLimitPolicies.Uploads),
                _ => new ConcurrencyLimiterOptions { PermitLimit = uploadPermits, QueueLimit = 0 }));

        var globalPermits = limits.Global.PermitLimit;
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(_ =>
            RateLimitPartition.GetConcurrencyLimiter(
                "global",
                _ => new ConcurrencyLimiterOptions { PermitLimit = globalPermits, QueueLimit = 0 }));
    }

    private static void TokenBucket(RateLimiterOptions options, string policy, TokenBucketSettings settings)
    {
        var bucket = new TokenBucketRateLimiterOptions
        {
            TokenLimit = settings.TokenLimit,
            TokensPerPeriod = settings.TokensPerPeriod,
            ReplenishmentPeriod = TimeSpan.FromSeconds(settings.ReplenishmentPeriodSeconds),
            QueueLimit = 0,
            AutoReplenishment = true,
        };
        options.AddPolicy(policy, context =>
            RateLimitPartition.GetTokenBucketLimiter(RateLimitPartitionKeys.For(context, policy), _ => bucket));
    }

    private static void ConfigureTimeouts(Microsoft.AspNetCore.Http.Timeouts.RequestTimeoutOptions options, ApiRequestTimeoutOptions timeouts)
    {
        Add(options, RequestTimeoutPolicies.Default, timeouts.DefaultSeconds);
        Add(options, RequestTimeoutPolicies.Uploads, timeouts.UploadSeconds);
        Add(options, RequestTimeoutPolicies.Download, timeouts.DownloadSeconds);
    }

    private static void Add(Microsoft.AspNetCore.Http.Timeouts.RequestTimeoutOptions options, string name, int seconds) =>
        options.AddPolicy(name, new RequestTimeoutPolicy
        {
            Timeout = TimeSpan.FromSeconds(seconds),
            TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
            WriteTimeoutResponse = RequestTimeoutWriter.WriteAsync,
        });
}
