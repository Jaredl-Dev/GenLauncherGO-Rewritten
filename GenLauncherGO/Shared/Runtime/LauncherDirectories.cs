using System;
using System.IO;
using GenLauncherGO.Shared.IO;

namespace GenLauncherGO.Shared.Runtime;

/// <summary>
///     Safely prepares the launcher-owned directories.
/// </summary>
internal static class LauncherDirectories
{
    /// <summary>
    ///     Creates the shared launcher-owned directories and confirms the launcher can create files in its data folder.
    /// </summary>
    /// <returns>
    ///     <see langword="false" /> when Windows denies creating the directories or files, so the launcher must move.
    /// </returns>
    public static bool TryPrepareLauncherDirectories(LauncherStoragePaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        try
        {
            OwnedDirectoryTree.EnsureExists(paths.ExecutableDirectory, paths.DataDirectory);
            OwnedDirectoryTree.EnsureExists(paths.DataDirectory, paths.LogsDirectory);
        }
        catch (Exception exception) when (DirectoryWriteProbe.IsWriteRefused(exception))
        {
            return false;
        }

        return DirectoryWriteProbe.ProbeFileCreation(paths.DataDirectory) == DirectoryWriteAccess.Allowed;
    }

    /// <summary>
    ///     Creates launcher-owned directories for one supported game and optionally clears its temporary files.
    /// </summary>
    public static void PrepareGameDirectories(LauncherPaths paths, bool cleanTemporaryDirectory)
    {
        ArgumentNullException.ThrowIfNull(paths);

        string dataDirectory = Path.GetDirectoryName(paths.OwnedGameDataDirectory)
                               ?? throw new InvalidDataException(
                                   "A per-game data directory must have an owning shared data directory.");
        OwnedDirectoryTree.EnsureExists(dataDirectory, paths.OwnedGameDataDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.RuntimeDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.CacheDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.ImagesDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.ModsDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.TempDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.DeploymentDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.IntegrityDirectory);
        OwnedDirectoryTree.EnsureExists(paths.OwnedGameDataDirectory, paths.StateDirectory);

        if (cleanTemporaryDirectory)
        {
            // Staged packages are kept: a download the launcher suspended on close leaves its partial content
            // here, and that content is exactly what lets the next session resume instead of starting over.
            OwnedDirectoryTree.PrepareEmptyExcept(
                paths.OwnedGameDataDirectory,
                paths.TempDirectory,
                paths.PackagesDirectory);
        }
    }
}
