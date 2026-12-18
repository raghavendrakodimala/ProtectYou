using Microsoft.Extensions.Logging;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Infrastructure.Logging;

/// <summary>
/// Source-generated log events of letter rendering, event ids 5000–5999 (HLD-6.16, LLD-H54 H54-5 "Log classes",
/// QH54-03, R1-11). Template key, recipient type and the failing key or placeholder names only: never a recipient
/// name, an argument value or letter text (HLD-6.11).
/// </summary>
internal static partial class LetterLog
{
    /// <summary>
    /// A letter could not be rendered; written by <c>ResxLetterRenderer</c> immediately before it throws
    /// <c>LetterRenderException</c> (LLD-2.9 step 2, R1-11). The command still commits with <c>NotificationFailed</c>.
    /// </summary>
    /// <param name="logger">The renderer's logger.</param>
    /// <param name="templateKey">The draft's template key.</param>
    /// <param name="recipientType">The draft's recipient type.</param>
    /// <param name="failing">The failing resource key or placeholder names, comma-separated.</param>
    [LoggerMessage(
        EventId = 5000,
        Level = LogLevel.Warning,
        Message = "Letter render failed: template {TemplateKey}, recipient type {RecipientType}, failing {Failing}")]
    public static partial void LetterRenderFailed(ILogger logger, LetterTemplateKey templateKey, RecipientType recipientType, string failing);
}
