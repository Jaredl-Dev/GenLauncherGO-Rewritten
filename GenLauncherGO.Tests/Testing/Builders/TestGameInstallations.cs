using System.IO;
using GenLauncherGO.Features.Settings.Installations;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

/// <summary>
///     Builds game folders the launcher recognizes, and the real service that validates them.
/// </summary>
internal static class TestGameInstallations
{
    /// <summary>
    ///     Builds the service with an empty registry, so discovery never finds a game installed on this computer.
    /// </summary>
    public static WindowsGameInstallationService CreateService()
    {
        return new WindowsGameInstallationService(
            Substitute.For<IGameInstallationRegistry>(),
            NullLogger<WindowsGameInstallationService>.Instance);
    }

    /// <summary>
    ///     Creates a folder that validates as an installation of the game, and returns its path.
    /// </summary>
    public static string CreateGameDirectory(TestDirectory directory, string relativePath, SupportedGame game)
    {
        string gameDirectory = directory.CreateDirectory(relativePath);
        foreach (string archiveName in LauncherFileSystemLayout.GetGameArchiveNames(game))
        {
            directory.CreateFile(Path.Combine(relativePath, archiveName));
        }

        return gameDirectory;
    }
}
