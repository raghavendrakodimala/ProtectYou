using Microsoft.Extensions.Logging;

namespace ProtectYou.Infrastructure.Logging;

/// <summary>
/// Source-generated log events of the reference data and configuration area, event ids 8000–8999
/// (HLD-6.16, LLD-H54 H54-5 "Log classes", QH54-03). Counts only: never a code, path or configuration value.
/// </summary>
internal static partial class ConfigurationLog
{
    /// <summary>
    /// The validated <c>BusinessDefaults</c> section was converted into its snapshot (once per snapshot load).
    /// </summary>
    /// <param name="logger">The logger of the component that built the snapshot.</param>
    /// <param name="currencyCount">The number of configured currencies.</param>
    /// <param name="marketCount">The number of configured markets.</param>
    /// <param name="declineReasonCount">The number of configured decline reasons.</param>
    /// <param name="documentTypeCount">The number of configured document types.</param>
    /// <param name="fileKindCount">The number of accepted file kinds.</param>
    /// <param name="notificationTriggerCount">The number of switched-on notification triggers.</param>
    [LoggerMessage(
        EventId = 8000,
        Level = LogLevel.Information,
        Message = "Business defaults loaded: {CurrencyCount} currencies, {MarketCount} markets, {DeclineReasonCount} decline reasons, {DocumentTypeCount} document types, {FileKindCount} file kinds, {NotificationTriggerCount} notification triggers")]
    public static partial void BusinessDefaultsLoaded(
        ILogger logger,
        int currencyCount,
        int marketCount,
        int declineReasonCount,
        int documentTypeCount,
        int fileKindCount,
        int notificationTriggerCount);
}
