namespace ProtectYou.Infrastructure.Configuration;

/// <summary>
/// The <c>Documents</c> configuration section (LLD-7, HLD-6.10, SEC-06): the document root. The value is passed
/// through <see cref="Environment.ExpandEnvironmentVariables"/> before validation (the default is
/// <c>%LOCALAPPDATA%\ProtectYou\documents</c>; CI sets an absolute path) and validated at start-up by
/// <c>DocumentRootValidator</c>. Settable property for the configuration binder (LLD-H54 P7).
/// </summary>
public sealed class DocumentsOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "Documents";

    /// <summary>The document root folder (absolute after expansion).</summary>
    public string RootPath { get; set; } = string.Empty;
}
