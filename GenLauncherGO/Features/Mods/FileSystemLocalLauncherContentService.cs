using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenLauncherGO.Features.Mods.Images;
using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Mods;

/// <summary>
///     Performs local file-system operations for launcher-managed mods, patches, add-ons, and cached images.
/// </summary>
internal sealed class FileSystemLocalLauncherContentService
{
    /// <summary>
    ///     The HRESULT of <c>ERROR_SHARING_VIOLATION</c>, raised when another handle already holds a file in a way the
    ///     requested sharing does not allow.
    /// </summary>
    private const int ErrorSharingViolationHResult = unchecked((int)0x80070020);

    private readonly ILogger<FileSystemLocalLauncherContentService> _logger;

    public FileSystemLocalLauncherContentService(ILogger<FileSystemLocalLauncherContentService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Finds installed content versions under the launcher-owned mods directory.
    /// </summary>
    public IReadOnlyList<LauncherContentVersion> FindInstalledVersions(LauncherPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var versions = new List<LauncherContentVersion>();
        var modsDirectory = new DirectoryInfo(paths.ModsDirectory);
        if (!modsDirectory.Exists)
        {
            return versions;
        }

        FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
            paths.ModsDirectory,
            "Launcher content paths");
        FileSystemPathSafety.EnsureDirectoryTreeHasNoReparsePoints(
            paths.ModsDirectory,
            "Launcher content paths");

        foreach (DirectoryInfo contentDirectory in modsDirectory.GetDirectories())
        {
            AddInstalledVersions(contentDirectory, versions);
        }

        return versions;
    }

    /// <summary>
    ///     Determines whether another program still holds one of a version's files open for writing, as a copy into the
    ///     mods directory does until each file is complete.
    /// </summary>
    /// <remarks>
    ///     Each file is opened for reading while refusing to share write access, which fails while any other handle can
    ///     write it. File sizes and times cannot answer this instead: a folder listing can report a file's state from
    ///     before the copy finished, because Windows updates the listing lazily while the file is open.
    /// </remarks>
    public bool IsVersionBeingWritten(
        LauncherPaths paths,
        LauncherContentKey contentKey)
    {
        ArgumentNullException.ThrowIfNull(paths);

        OwnedContentPath? versionPath = LauncherContentPathResolver.ResolveVersionPath(paths, contentKey);
        if (versionPath is null || !Directory.Exists(versionPath.FullPath))
        {
            return false;
        }

        foreach (string filePath in Directory.EnumerateFiles(
                     versionPath.FullPath,
                     "*",
                     FileSystemPathSafety.CreateRecursiveNoLinksOptions()))
        {
            try
            {
                File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.Read).Dispose();
            }
            catch (IOException exception) when (exception.HResult == ErrorSharingViolationHResult)
            {
                return true;
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or
                                                  UnauthorizedAccessException)
            {
                // A file removed meanwhile, or one this account cannot read, is not a copy still in progress.
            }
        }

        return false;
    }

    /// <summary>
    ///     Removes empty package-recovery directories that no longer contain a durable backup.
    /// </summary>
    public void DeleteEmptyPackageBackupDirectories(LauncherPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        if (OwnedDirectoryTree.DeleteEmptyDirectories(paths.PackageBackupsDirectory))
        {
            _logger.LogDebug("Deleted the empty launcher package recovery directory.");
        }
    }

    /// <summary>
    ///     Deletes an installed content version from the launcher-owned mods directory.
    /// </summary>
    public void DeleteVersion(
        LauncherPaths paths,
        LauncherContentKey contentKey)
    {
        DeleteResolvedContent(
            paths,
            contentKey,
            LauncherContentPathResolver.ResolveVersionPath,
            "Deleted launcher content version");
    }

    /// <summary>
    ///     Deletes all installed content files for a content card from the launcher-owned mods directory.
    /// </summary>
    public void DeleteContent(
        LauncherPaths paths,
        LauncherContentKey contentKey)
    {
        DeleteResolvedContent(
            paths,
            contentKey,
            LauncherContentPathResolver.ResolveContentPath,
            "Deleted launcher content");
    }

    /// <summary>
    ///     Deletes resolved launcher content together with its resumable staging and durable recovery state.
    /// </summary>
    private void DeleteResolvedContent(
        LauncherPaths paths,
        LauncherContentKey contentKey,
        Func<LauncherPaths, LauncherContentKey, OwnedContentPath?> resolvePath,
        string deletionDescription)
    {
        ArgumentNullException.ThrowIfNull(paths);

        OwnedContentPath? resolvedPath;
        try
        {
            resolvedPath = resolvePath(paths, contentKey);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                "Refusing to delete a launcher content path outside the mods root.",
                exception);
        }

        if (resolvedPath is null)
        {
            return;
        }

        bool deletedContent = DeleteDirectoryIfExists(
            resolvedPath,
            deletionDescription,
            contentKey.Name,
            contentKey.Version);

        DeletePackageStagingDirectory(paths, resolvedPath, contentKey);
        DeletePackageBackupDirectory(paths, resolvedPath, contentKey);

        if (!deletedContent)
        {
            return;
        }

        OwnedContentPath? cleanupRoot = LauncherContentPathResolver.ResolveCleanupRootPath(paths, contentKey);
        if (cleanupRoot is not null)
        {
            OwnedDirectoryTree.DeleteEmptyDirectories(cleanupRoot);
        }
    }

    /// <summary>
    ///     Deletes the launcher-owned image cache when no content card still references the same content name.
    /// </summary>
    public void DeleteImagesIfUnused(
        LauncherPaths paths,
        LauncherContentKey contentKey,
        LauncherData launcherData)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(launcherData);

        if (string.IsNullOrWhiteSpace(contentKey.Name) ||
            ModificationImageCachePath.GetFolderOwners(launcherData, contentKey.Name).Any())
        {
            return;
        }

        string imageFolderPath = ModificationImageCachePath.GetDirectoryPath(
            paths,
            contentKey.ContentType,
            contentKey.Name);
        if (!Directory.Exists(imageFolderPath))
        {
            return;
        }

        var ownedImagePath = new OwnedContentPath(paths.ImagesDirectory, imageFolderPath);
        bool removedLinkedCache = FileSystemPathSafety.IsReparsePoint(imageFolderPath);
        if (!OwnedDirectoryTree.DeleteIfExists(ownedImagePath))
        {
            return;
        }

        if (removedLinkedCache)
        {
            _logger.LogWarning(
                "Removed linked modification image cache folder {ImageFolderName} without traversing its target.",
                Path.GetFileName(imageFolderPath));
            return;
        }

        _logger.LogDebug(
            "Deleted unused modification image cache folder {ImageFolderName}.",
        Path.GetFileName(imageFolderPath));
    }

    private static void AddInstalledVersions(
        DirectoryInfo contentDirectory,
        List<LauncherContentVersion> versions)
    {
        foreach (DirectoryInfo subDirectory in contentDirectory.GetDirectories())
        {
            ModificationType? childContentType =
                LauncherContentPathResolver.ResolveChildContentType(subDirectory.Name);

            if (childContentType.HasValue)
            {
                foreach (DirectoryInfo childDirectory in subDirectory.GetDirectories())
                {
                    AddInstalledChildVersions(
                        childDirectory,
                        contentDirectory.Name,
                        childContentType.Value,
                        versions);
                }

                continue;
            }

            if (IsInstallVersionDirectory(subDirectory))
            {
                versions.Add(new LauncherContentVersion(new LauncherContentInstallation
                {
                    Installed = true
                })
                {
                    ModificationType = ModificationType.Mod,
                    Name = contentDirectory.Name,
                    Version = subDirectory.Name
                });
            }
        }
    }

    private static void AddInstalledChildVersions(
        DirectoryInfo contentDirectory,
        string parentContentName,
        ModificationType contentType,
        List<LauncherContentVersion> versions)
    {
        foreach (DirectoryInfo versionDirectory in contentDirectory.GetDirectories())
        {
            if (!IsInstallVersionDirectory(versionDirectory))
            {
                continue;
            }

            versions.Add(new LauncherContentVersion(new LauncherContentInstallation
            {
                Installed = true
            })
            {
                ModificationType = contentType,
                Name = contentDirectory.Name,
                Version = versionDirectory.Name,
                ParentContentName = parentContentName
            });
        }
    }

    /// <summary>
    ///     Determines whether a version folder holds installed content, which it does from its first file on.
    /// </summary>
    internal static bool IsInstallVersionDirectory(DirectoryInfo directory)
    {
        return directory.Exists && directory.EnumerateFiles("*", SearchOption.AllDirectories).Any();
    }

    /// <summary>
    ///     Deletes the temporary package staging directory for a content version when it exists.
    /// </summary>
    private void DeletePackageStagingDirectory(
        LauncherPaths paths,
        OwnedContentPath versionPath,
        LauncherContentKey contentKey)
    {
        OwnedContentPath packageStagingPath = paths.GetPackageTemporaryPath(versionPath);

        DeleteDirectoryIfExists(
            packageStagingPath,
            "Deleted temporary launcher package staging folder for",
            contentKey.Name,
            contentKey.Version);
        DeleteEmptyPackageStagingParents(packageStagingPath);
    }

    /// <summary>
    ///     Deletes the durable recovery backup for content the user deliberately removed.
    /// </summary>
    private void DeletePackageBackupDirectory(
        LauncherPaths paths,
        OwnedContentPath installedPath,
        LauncherContentKey contentKey)
    {
        OwnedContentPath packageBackupPath = paths.GetPackageBackupPath(installedPath);

        DeleteDirectoryIfExists(
            packageBackupPath,
            "Deleted obsolete launcher package recovery backup for",
            contentKey.Name,
            contentKey.Version);
        DeleteEmptyPackageBackupParents(packageBackupPath);
    }

    /// <summary>
    ///     Deletes empty package staging parent directories without crossing outside the package staging root.
    /// </summary>
    private void DeleteEmptyPackageStagingParents(OwnedContentPath packageStagingPath)
    {
        foreach (string deletedDirectory in OwnedDirectoryTree.DeleteEmptyParents(
                     packageStagingPath.OwnerRoot,
                     packageStagingPath.FullPath))
        {
            _logger.LogDebug(
                "Deleted empty temporary launcher package staging folder {StagingFolderName}.",
                    Path.GetFileName(deletedDirectory));
        }
    }

    /// <summary>
    ///     Deletes empty recovery-backup parent directories without crossing outside the package backup root.
    /// </summary>
    private void DeleteEmptyPackageBackupParents(OwnedContentPath packageBackupPath)
    {
        foreach (string deletedDirectory in OwnedDirectoryTree.DeleteEmptyParentsIncludingRoot(
                     packageBackupPath.OwnerRoot,
                     packageBackupPath.FullPath))
        {
            _logger.LogDebug(
                "Deleted empty launcher package recovery folder {BackupFolderName}.",
                    Path.GetFileName(deletedDirectory));
        }
    }

    private bool DeleteDirectoryIfExists(
        OwnedContentPath ownedPath,
        string deletionDescription,
        string contentName,
        string contentVersion)
    {
        if (!OwnedDirectoryTree.DeleteIfExists(ownedPath))
        {
            return false;
        }

        // The template stays constant so structured sinks can group these; the part
        // that varies per caller is carried as a property rather than in the template.
        _logger.LogInformation(
            "{DeletionDescription} {ContentName} {ContentVersion}.",
            deletionDescription,
            contentName,
            contentVersion);
        return true;
    }
}
