using Microsoft.Extensions.DependencyInjection;

namespace ProtectYou.Api.Common;

/// <summary>
/// The <c>ProblemDetailsOptions.CustomizeProblemDetails</c> hook (LLD-2.11 "<c>ProblemDetailsMapper</c> and
/// validation"; H52; SEC-11), registered through <c>AddProblemDetails(o =&gt; o.CustomizeProblemDetails = …)</c>. It runs
/// for every body the problem-details service writes.
/// </summary>
/// <remarks>
/// <para>
/// A framework <see cref="HttpValidationProblemDetails"/> (one without a <c>code</c> member) becomes
/// <c>VALIDATION_FAILED</c>: each <c>errors</c> entry holds a rule token from <see cref="ValidationRules"/> (the
/// DataAnnotations <c>ErrorMessage</c>), and the token is replaced by <c>VALIDATION_FAILED.Field.&lt;field&gt;.&lt;Rule&gt;</c>,
/// else <c>VALIDATION_FAILED.Field.&lt;Rule&gt;</c>; an unknown token reads as <c>Invalid</c>. <c>type</c>, <c>title</c>,
/// <c>detail</c>, <c>status</c>, <c>code</c> and <c>traceId</c> come from <see cref="ProblemDetailsMapper"/>, so the
/// framework path and the Api's own producers give the same body. No submitted value is ever echoed.
/// </para>
/// <para>
/// A body that does not parse or convert (bad JSON, a wrong type, a numeric or unknown enum name) comes from the
/// framework under JSON-path keys (<c>$</c>, <c>$.followUpDate</c>, <c>$.items[0].x</c>) with parser text: every such key
/// folds into one <c>body</c> entry with rule <c>Invalid</c>; field-name keys (DataAnnotations) are kept.
/// </para>
/// <para>
/// Every body's <c>traceId</c> is set to the W3C trace id (<see cref="ProblemDetailsMapper.TraceId"/>, LLD-H54 H54-5),
/// replacing the framework default (the full <c>Activity.Id</c>).
/// </para>
/// </remarks>
public static class ValidationProblemRewriter
{
    /// <summary>The field reported for a body that does not parse or bind (LLD-2.11; API conventions "Enums on input").</summary>
    public const string BodyField = "body";

    /// <summary>Rewrites a framework validation problem and sets the trace id of every problem.</summary>
    /// <param name="context">The problem being written.</param>
    public static void Customize(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var problem = context.ProblemDetails;
        if (problem is HttpValidationProblemDetails validation && !problem.Extensions.ContainsKey(ProblemDetailsMapper.CodeMember))
        {
            var mapper = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsMapper>();
            FieldError[] fields =
            [
                .. validation.Errors.Where(entry => !IsJsonPath(entry.Key))
                    .SelectMany(entry => entry.Value.DefaultIfEmpty(ValidationRules.Invalid)
                        .Select(token => new FieldError(entry.Key, token))),
                .. validation.Errors.Keys.Any(IsJsonPath) ? [new FieldError(BodyField, ValidationRules.Invalid)] : Array.Empty<FieldError>(),
            ];

            var mapped = (HttpValidationProblemDetails)mapper.ToProblem(ApiErrors.ValidationFailed(fields), context.HttpContext);
            validation.Type = mapped.Type;
            validation.Title = mapped.Title;
            validation.Status = mapped.Status;
            validation.Detail = mapped.Detail;
            validation.Instance = null;
            validation.Errors.Clear();
            foreach (var (field, messages) in mapped.Errors)
            {
                validation.Errors[field] = messages;
            }

            validation.Extensions.Clear();
            foreach (var (name, value) in mapped.Extensions)
            {
                validation.Extensions[name] = value;
            }
        }

        problem.Extensions[ProblemDetailsMapper.TraceIdMember] = ProblemDetailsMapper.TraceId(context.HttpContext);
    }

    /// <summary>
    /// True for a JSON-path key the framework uses for a body that does not parse or convert (<c>$</c>, <c>$.x</c>,
    /// <c>$[0]</c>); such keys fold into one <see cref="BodyField"/> entry and are never echoed (SEC-11).
    /// </summary>
    private static bool IsJsonPath(string key) =>
        key == "$" || key.StartsWith("$.", StringComparison.Ordinal) || key.StartsWith("$[", StringComparison.Ordinal);
}
