using System;
using System.Linq;
using System.Reflection;

namespace GenLauncherGO.Shared.Runtime;

/// <summary>
///     Stores launcher constants used by the Avalonia startup and shell UI.
/// </summary>
internal static class LauncherApplicationDefaults
{
    internal const string GeneralsOnlineDiscordUrl = "https://discord.playgenerals.online/";

    internal const string UnavailableLauncherVersion = "Failed to retrieve";

    private const string GeneralsRepositoryUrl =
        "https://raw.githubusercontent.com/p0ls3r/GenLauncherModsData/master/ReposModificationDataGenerals3.yaml";

    private const string ZeroHourRepositoryUrl =
        "https://raw.githubusercontent.com/p0ls3r/GenLauncherModsData/master/ReposModificationDataZH3.yaml";

    private const string LauncherRepositoryUrlMetadataName = "VelopackUpdateRepositoryUrl";

    /// <summary>
    ///     Returns the address of the remote catalog that lists one game's modifications.
    /// </summary>
    internal static Uri GetCatalogUri(SupportedGame game)
    {
        return new Uri(PerGame.Select(game, GeneralsRepositoryUrl, ZeroHourRepositoryUrl), UriKind.Absolute);
    }

    /// <summary>
    ///     Returns the launcher's own GitHub repository, which also publishes its application updates.
    /// </summary>
    /// <remarks>
    ///     The URL is stamped into the assembly from the <c>VelopackUpdateRepositoryUrl</c> build property, so the
    ///     update feed and the launcher's GitHub links always point at the same repository.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Thrown when the build did not stamp the URL.</exception>
    internal static string GetLauncherRepositoryUrl()
    {
        return typeof(LauncherApplicationDefaults).Assembly
                   .GetCustomAttributes<AssemblyMetadataAttribute>()
                   .Single(attribute =>
                       string.Equals(attribute.Key, LauncherRepositoryUrlMetadataName, StringComparison.Ordinal))
                   .Value
               ?? throw new InvalidOperationException("The launcher repository URL assembly metadata is missing.");
    }

    /// <summary>
    ///     Returns the launcher's GitHub releases list, which shows each release's notes, newest first.
    /// </summary>
    /// <remarks>
    ///     Linking the list rather than one release's page also covers versions an update skipped, and keeps the
    ///     launcher independent of how the Publish release workflow names its tags.
    /// </remarks>
    internal static string GetLauncherReleasesUrl()
    {
        return $"{GetLauncherRepositoryUrl()}/releases";
    }
}
