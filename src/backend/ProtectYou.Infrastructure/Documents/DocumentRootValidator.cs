using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using ProtectYou.Infrastructure.Configuration;

namespace ProtectYou.Infrastructure.Documents;

/// <summary>
/// Start-up validation of the document root (LLD-7 "Root validation at start-up", SEC-06, HLD-6.10). Registered with
/// <c>ValidateOnStart</c>, so a refused root stops the host. The root (already expanded with
/// <see cref="Environment.ExpandEnvironmentVariables"/>) must be absolute, not a drive root, not the user-profile
/// folder itself, not inside a git repository (any ancestor holding <c>.git</c>) and not inside the web root. A root
/// that passes is created if missing. Messages come from <c>ConfigurationMessages</c>
/// (<c>Documents.RootPath.&lt;Rule&gt;</c>, H52) and never echo the path.
/// </summary>
/// <param name="environment">The web host environment, for the web root.</param>
public sealed class DocumentRootValidator(IWebHostEnvironment environment) : IValidateOptions<DocumentsOptions>
{
    private const string GitEntry = ".git";

    /// <summary>The framework's default web root folder name, used when the folder does not exist yet.</summary>
    private const string DefaultWebRootFolder = "wwwroot";

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, DocumentsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var configured = options.RootPath;
        if (string.IsNullOrWhiteSpace(configured) || !Path.IsPathFullyQualified(configured))
        {
            return ValidateOptionsResult.Fail(ConfigurationText.Get(ConfigurationMessageKeys.RootPathNotAbsolute));
        }

        var root = Normalize(configured);
        var failures = new List<string>();

        if (string.Equals(root, Normalize(Path.GetPathRoot(root)!), PathComparison))
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.RootPathDriveRoot));
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile) && string.Equals(root, Normalize(profile), PathComparison))
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.RootPathProfileFolder));
        }

        if (IsInsideRepository(root))
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.RootPathInsideRepository));
        }

        var webRoot = environment.WebRootPath;
        if (string.IsNullOrEmpty(webRoot))
        {
            webRoot = Path.Combine(environment.ContentRootPath, DefaultWebRootFolder);
        }

        if (IsSameOrUnder(root, Normalize(webRoot)))
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.RootPathInsideWebRoot));
        }

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        Directory.CreateDirectory(root);
        return ValidateOptionsResult.Success;
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsSameOrUnder(string path, string folder) =>
        string.Equals(path, folder, PathComparison)
        || path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, PathComparison);

    /// <summary>True when the root or any ancestor holds a <c>.git</c> folder or file (a worktree has a file).</summary>
    private static bool IsInsideRepository(string root)
    {
        for (var folder = root; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            var git = Path.Combine(folder, GitEntry);
            if (Directory.Exists(git) || File.Exists(git))
            {
                return true;
            }
        }

        return false;
    }
}
