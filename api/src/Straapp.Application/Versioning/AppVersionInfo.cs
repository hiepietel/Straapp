using System.Globalization;
using System.Reflection;

namespace Straapp.Application.Versioning;

/// <summary>Which build of the app is running: its version, the commit it was built from and when.</summary>
/// <param name="Version">SemVer from the VERSION file, or "0.0.0" when the build wasn't given one.</param>
/// <param name="Commit">Short (7 character) commit hash, or null when the build didn't know it.</param>
/// <param name="BuiltAt">When the image was built, or null for a local build.</param>
public sealed record AppVersionInfo(string Version, string? Commit, DateTimeOffset? BuiltAt)
{
    public const string DefaultVersion = "0.0.0";
    public const string BuildTimestampKey = "BuildTimestamp";
    private const int ShortCommitLength = 7;

    /// <summary>Reads the version attributes the build (api/Directory.Build.props) stamps on an assembly.</summary>
    public static AppVersionInfo FromAssembly(Assembly assembly) => Parse(
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == BuildTimestampKey)?.Value);

    /// <summary>
    /// Splits an InformationalVersion such as "1.2.3+abc1234" (the SDK may append the full 40 character
    /// hash) into version and short commit, and reads an ISO 8601 build time.
    /// </summary>
    public static AppVersionInfo Parse(string? informationalVersion, string? buildTimestamp)
    {
        var parts = (informationalVersion ?? "").Trim().Split('+', 2);
        var version = parts[0].Trim();
        var commit = parts.Length > 1 ? parts[1].Trim() : "";

        return new AppVersionInfo(
            version.Length > 0 ? version : DefaultVersion,
            commit.Length == 0 ? null : commit.Length > ShortCommitLength ? commit[..ShortCommitLength] : commit,
            DateTimeOffset.TryParse(buildTimestamp, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var builtAt)
                ? builtAt
                : null);
    }
}
