using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Resources;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common.Logging;
using ProtectYou.Api.Resources;
using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.Common.Text;

/// <summary>
/// Resolves the Api's user-displayed text from <c>ErrorMessages.resx</c> (LLD-2.7 "Resource keys and arguments";
/// LLD-2.11 "Resolution, fallback and logging"; SQ-13; H52, HLD-6.15, ADR-0015): <c>ProblemDetails</c> titles and
/// details of every <see cref="DomainError"/> (Domain and Api producers) and validation field messages.
/// </summary>
/// <param name="defaults">The business defaults (currency minor units for amounts).</param>
/// <param name="localization">Request localization options (the default language).</param>
/// <param name="logger">The logger for missing or unfillable entries.</param>
/// <remarks>
/// <para>
/// Lookups use <see cref="ResourceManager.GetString(string, CultureInfo)"/> with the given culture, which walks the
/// culture chain (<c>fr-FR</c> → <c>fr</c> → neutral English) by itself. A null culture means the default language,
/// read from <see cref="RequestLocalizationOptions.DefaultRequestCulture"/> (R7.1-1; never <c>TextLanguages</c>).
/// Templates are filled by the Api's linked <see cref="TemplateFormatter"/> with an <see cref="ApiTextValueContext"/>
/// for the same culture.
/// </para>
/// <para>
/// A missing entry or a fill failure logs <see cref="PipelineLog.TextResourceMissing"/> (1004, <c>Error</c>) with the
/// key, code and placeholder names only, then returns the neutral <c>INTERNAL_ERROR</c> texts; a raw key is never
/// returned. The completeness and placeholder tests (T-COMP, T-PH) keep this path unreachable in a passing build.
/// </para>
/// </remarks>
public sealed class ApiText(
    IBusinessDefaults defaults,
    IOptions<RequestLocalizationOptions> localization,
    ILogger<ApiText> logger)
{
    /// <summary>
    /// Base name of the error resources, for tests that open them with
    /// <c>new ResourceManager(ApiText.ErrorMessagesBaseName, typeof(ApiText).Assembly)</c> (R7.1-9).
    /// </summary>
    public const string ErrorMessagesBaseName = "ProtectYou.Api.Resources.ErrorMessages";

    /// <summary>
    /// Base name of the display-text resources, for tests that open them with
    /// <c>new ResourceManager(ApiText.DisplayTextBaseName, typeof(ApiText).Assembly)</c> (R7.1-9).
    /// </summary>
    public const string DisplayTextBaseName = "ProtectYou.Api.Resources.DisplayText";

    private const string FieldPrefix = "VALIDATION_FAILED.Field.";

    private static readonly ResourceManager Resources = new(typeof(ErrorMessages));
    private static readonly ResourceManager DisplayResources = new(typeof(DisplayText));

    private readonly IBusinessDefaults defaults = defaults ?? throw new ArgumentNullException(nameof(defaults));
    private readonly IOptions<RequestLocalizationOptions> localization = localization ?? throw new ArgumentNullException(nameof(localization));
    private readonly ILogger<ApiText> logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>The default language: <c>RequestLocalizationOptions.DefaultRequestCulture.UICulture</c>.</summary>
    public CultureInfo DefaultLanguage => localization.Value.DefaultRequestCulture.UICulture;

    /// <summary>
    /// The UI culture of a request (LLD-2.11 "Culture of a request"): the request-localization feature's UI culture,
    /// else the default language. The feature stays on the context, so handlers that run outside request
    /// localization still use the request's language (LD-24).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The culture to resolve text in.</returns>
    public CultureInfo RequestCulture(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Features.Get<IRequestCultureFeature>()?.RequestCulture.UICulture ?? DefaultLanguage;
    }

    /// <summary>
    /// The <c>ProblemDetails</c> title and detail of an error: <c>&lt;CODE&gt;.Title</c> and
    /// <c>&lt;CODE&gt;.Detail[.&lt;Variant&gt;]</c>, the detail filled from <see cref="DomainError.Args"/>. On a missing
    /// entry or fill failure, the neutral <c>INTERNAL_ERROR</c> title and detail (the caller keeps the original status
    /// and code).
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="culture">The request UI culture, or null for the default language.</param>
    /// <returns>The title and detail.</returns>
    public ProblemText Problem(DomainError error, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(error);

        var titleKey = error.Code + ".Title";
        var detailKey = error.Variant is null ? error.Code + ".Detail" : error.Code + ".Detail." + error.Variant;
        var resolved = culture ?? DefaultLanguage;

        if (!TryFill(titleKey, resolved, [], out var title))
        {
            Missing(titleKey, error.Code, []);
            return InternalErrorText();
        }

        var args = error.Args.ToArray();
        if (!TryFill(detailKey, resolved, args, out var detail))
        {
            Missing(detailKey, error.Code, args);
            return InternalErrorText();
        }

        return new ProblemText(title, detail);
    }

    /// <summary>
    /// The message of one <c>VALIDATION_FAILED</c> field error (LLD-2.11): <c>VALIDATION_FAILED.Field.&lt;field&gt;.&lt;Rule&gt;</c>,
    /// else <c>VALIDATION_FAILED.Field.&lt;Rule&gt;</c>. An unknown rule token reads as
    /// <see cref="ValidationRules.Invalid"/>. Never echoes a submitted value (SEC-11).
    /// </summary>
    /// <param name="field">The wire field name.</param>
    /// <param name="rule">A <see cref="ValidationRules"/> token.</param>
    /// <param name="culture">The request UI culture, or null for the default language.</param>
    /// <returns>The message.</returns>
    public string FieldMessage(string field, string rule, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(field);

        var token = ValidationRules.IsKnown(rule) ? rule : ValidationRules.Invalid;
        var resolved = culture ?? DefaultLanguage;

        if (TryFill(FieldPrefix + field + "." + token, resolved, [], out var specific))
        {
            return specific;
        }

        var genericKey = FieldPrefix + token;
        if (TryFill(genericKey, resolved, [], out var generic))
        {
            return generic;
        }

        Missing(genericKey, ApiErrors.ValidationFailedCode, []);
        return InternalErrorText().Detail;
    }

    /// <summary>
    /// Fills any entry of the error resources with typed arguments (H54-2: <c>params ReadOnlySpan</c>). On a missing
    /// entry or fill failure, logs and returns the neutral <c>INTERNAL_ERROR</c> detail.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="code">The code the text belongs to (logged on failure).</param>
    /// <param name="culture">The request UI culture, or null for the default language.</param>
    /// <param name="args">The named, typed arguments.</param>
    /// <returns>The filled text.</returns>
    public string Format(string key, string code, CultureInfo? culture, params ReadOnlySpan<MessageArg> args)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(code);

        var values = args.ToArray();
        if (TryFill(key, culture ?? DefaultLanguage, values, out var text))
        {
            return text;
        }

        Missing(key, code, values);
        return InternalErrorText().Detail;
    }

    /// <summary>
    /// Display text carried in a DTO (LLD-2.7 "Display text in DTOs"): an entry of <c>DisplayText.resx</c> filled with
    /// typed arguments. On a missing entry or fill failure, logs and returns the neutral <c>INTERNAL_ERROR</c> detail.
    /// </summary>
    /// <param name="key">A <see cref="DisplayTextKeys"/> constant.</param>
    /// <param name="culture">The request UI culture, or null for the default language.</param>
    /// <param name="args">The named, typed arguments.</param>
    /// <returns>The filled text.</returns>
    public string Display(string key, CultureInfo? culture, params ReadOnlySpan<MessageArg> args)
    {
        ArgumentNullException.ThrowIfNull(key);

        var values = args.ToArray();
        if (TryFill(DisplayResources, key, culture ?? DefaultLanguage, values, out var text))
        {
            return text;
        }

        Missing(key, key, values);
        return InternalErrorText().Detail;
    }

    /// <summary>
    /// The text of a display-only reason code (DQ-3, LD-28): the <c>&lt;CODE&gt;.Detail</c> entry of the error resources,
    /// for <c>PaymentSummaryDto.retryUnavailableReason</c>.
    /// </summary>
    /// <param name="reasonCode">The code the Domain returned (<c>DomainErrors.RetryIndemnityNotApprovedCode</c>).</param>
    /// <param name="culture">The request UI culture, or null for the default language.</param>
    /// <returns>The text.</returns>
    public string RetryUnavailable(string reasonCode, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(reasonCode);

        return Format(reasonCode + ".Detail", reasonCode, culture);
    }

    /// <summary>The neutral <c>INTERNAL_ERROR</c> texts; their absence is a build defect (T-COMP).</summary>
    private static ProblemText InternalErrorText() =>
        new(Neutral(ApiErrors.InternalErrorCode + ".Title"), Neutral(ApiErrors.InternalErrorCode + ".Detail"));

    private static string Neutral(string key) =>
        Resources.GetString(key, CultureInfo.InvariantCulture) is { Length: > 0 } text
            ? text
            : throw new InvalidOperationException($"Resource key '{key}' is missing from {ErrorMessagesBaseName}.");

    private bool TryFill(string key, CultureInfo culture, MessageArg[] args, [NotNullWhen(true)] out string? text) =>
        TryFill(Resources, key, culture, args, out text);

    private bool TryFill(ResourceManager manager, string key, CultureInfo culture, MessageArg[] args, [NotNullWhen(true)] out string? text)
    {
        text = null;
        var template = manager.GetString(key, culture);
        if (string.IsNullOrEmpty(template))
        {
            return false;
        }

        try
        {
            text = TemplateFormatter.Fill(key, template, args, new ApiTextValueContext(defaults, localization, culture));
            return true;
        }
        catch (TemplateFormatException)
        {
            return false;
        }
    }

    private void Missing(string key, string code, MessageArg[] args)
    {
        if (logger.IsEnabled(LogLevel.Error))
        {
            PipelineLog.TextResourceMissing(logger, key, code, string.Join(", ", args.Select(a => a.Name)));
        }
    }
}

/// <summary>The resolved <c>ProblemDetails</c> title and detail of an error (LLD-2.11 class diagram).</summary>
/// <param name="Title">The <c>title</c>.</param>
/// <param name="Detail">The <c>detail</c>.</param>
public sealed record ProblemText(string Title, string Detail);
