namespace ProtectYou.Api.Common.Text;

/// <summary>
/// Keys of the start-up family (<c>StartupMessages.resx</c>) and each key's argument names (LLD-2.11 "Start-up and
/// operator texts"). The completeness and placeholder tests (T-COMP, T-PH) read this class.
/// </summary>
public static class StartupMessageKeys
{
    /// <summary>The environment is not on the allow-list (Security step 1). Args: <c>environment</c>, <c>allowedEnvironments</c>.</summary>
    public const string EnvironmentRefused = "Startup.EnvironmentRefused";

    /// <summary>Separator between list items.</summary>
    public const string ListSeparator = "Startup.ListSeparator";

    /// <summary>Separator before the last item of an alternatives list.</summary>
    public const string ListSeparatorLast = "Startup.ListSeparator.Last";

    /// <summary><c>ConnectionStrings:Workbench</c> is not set (Security step 3).</summary>
    public const string ConnectionStringMissing = "Startup.ConnectionStringMissing";

    /// <summary><c>ConnectionStrings:Workbench</c> does not parse or sets Include Error Detail (Security step 3).</summary>
    public const string ConnectionStringInvalid = "Startup.ConnectionStringInvalid";

    /// <summary><c>Demo:Password</c> is not set (Security step 3).</summary>
    public const string DemoPasswordMissing = "Startup.DemoPasswordMissing";

    /// <summary>The host is bound to a non-loopback address (Security step 5). Args: <c>addresses</c>.</summary>
    public const string NonLoopbackBinding = "Startup.NonLoopbackBinding";

    /// <summary><c>Localization:SupportedLanguages</c> is empty or missing (Security step 2b, LD-29).</summary>
    public const string SupportedLanguagesEmpty = "Startup.SupportedLanguagesEmpty";

    /// <summary>An entry is not a predefined culture name (Security step 2b). Args: <c>language</c>.</summary>
    public const string SupportedLanguageInvalid = "Startup.SupportedLanguageInvalid";

    /// <summary>An entry is listed more than once, compared case-insensitively (Security step 2b). Args: <c>language</c>.</summary>
    public const string SupportedLanguageDuplicate = "Startup.SupportedLanguageDuplicate";

    /// <summary>The first entry is not the neutral resources language (Security step 2b). Args: <c>language</c>, <c>neutralLanguage</c>.</summary>
    public const string DefaultLanguageMismatch = "Startup.DefaultLanguageMismatch";

    /// <summary>A non-default language has no satellite resources for a family (Security step 2b). Args: <c>language</c>, <c>family</c>.</summary>
    public const string LanguageResourcesMissing = "Startup.LanguageResourcesMissing";

    /// <summary>The host verb <c>migrate</c> applied the migrations (LLD-1, Migration plan); written to standard output.</summary>
    public const string VerbMigrateCompleted = "Verb.MigrateCompleted";

    /// <summary>The host verb <c>reseed</c> emptied and seeded the database (Security step 4, FR-131); written to standard output. Args: <c>claims</c>.</summary>
    public const string VerbReseedCompleted = "Verb.ReseedCompleted";

    /// <summary>The command (the first argument that is not a configuration option) is not a host verb (LLD-1); exit code 1. Args: <c>verb</c>.</summary>
    public const string VerbUnknown = "Verb.Unknown";

    /// <summary><c>reseed</c> refused: the environment is not allowed (Security step 4, SEC-02). Args: <c>environment</c>.</summary>
    public const string ReseedEnvironmentRefused = "Reseed.EnvironmentRefused";

    /// <summary><c>reseed</c> refused: a database host is not loopback (Security step 4, SEC-02). No args: the connection string is never echoed.</summary>
    public const string ReseedDatabaseHostNotLoopback = "Reseed.DatabaseHostNotLoopback";

    /// <summary>A <c>RateLimiting</c> or <c>RequestTimeouts</c> value is not a positive whole number (LLD-H54 H54-4 "Options"). Args: <c>setting</c>.</summary>
    public const string SettingInvalid = "Startup.SettingInvalid";

    /// <summary><c>reseed --dataset</c> names a dataset other than the allowed ones (T8.10); exit code 1. Args: <c>dataset</c>, <c>allowedDatasets</c>.</summary>
    public const string VerbUnknownDataset = "Verb.UnknownDataset";

    /// <summary>Every key of the family with its argument names (the placeholders its English text must have).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ArgumentNames { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [EnvironmentRefused] = ["environment", "allowedEnvironments"],
            [ListSeparator] = [],
            [ListSeparatorLast] = [],
            [ConnectionStringMissing] = [],
            [ConnectionStringInvalid] = [],
            [DemoPasswordMissing] = [],
            [NonLoopbackBinding] = ["addresses"],
            [SupportedLanguagesEmpty] = [],
            [SupportedLanguageInvalid] = ["language"],
            [SupportedLanguageDuplicate] = ["language"],
            [DefaultLanguageMismatch] = ["language", "neutralLanguage"],
            [LanguageResourcesMissing] = ["language", "family"],
            [VerbMigrateCompleted] = [],
            [VerbReseedCompleted] = ["claims"],
            [VerbUnknown] = ["verb"],
            [ReseedEnvironmentRefused] = ["environment"],
            [ReseedDatabaseHostNotLoopback] = [],
            [SettingInvalid] = ["setting"],
            [VerbUnknownDataset] = ["dataset", "allowedDatasets"],
        }.AsReadOnly();
}
