using System;
using System.Collections.Generic;
using System.IO;
using GenLauncherGO.Shared.IO;

namespace GenLauncherGO.Features.Startup;

/// <summary>
///     Defines the canonical launcher-owned folder layout and supported game file names.
/// </summary>
internal static class LauncherFileSystemLayout
{
    public const string LauncherDataFolderName = "GenLauncherGO Data";

    internal const string GeneralsDataFolderName = "C&C Generals Data";

    internal const string ZeroHourDataFolderName = "C&C Zero Hour Data";

    internal const string RuntimeFolderName = "Runtime";

    internal const string CacheFolderName = "Cache";

    internal const string ImagesFolderName = "Images";

    internal const string ModsFolderName = "Mods";

    internal const string LogsFolderName = "Logs";

    internal const string TempFolderName = "Temp";

    internal const string DeploymentFolderName = "Deployment";

    internal const string IntegrityFolderName = "Integrity";

    internal const string StateFolderName = "State";

    internal const string PackageBackupsFolderName = "PackageBackups";

    public const string PackagesFolderName = "Packages";

    public const string ManualImportFolderName = "ManualImport";

    public const string AddonsFolderName = "Addons";

    public const string PatchesFolderName = "Patches";

    private const string ZeroHourCommunityExecutableFileName = "generalszh.exe";

    private const string GeneralsCommunityExecutableFileName = "generalsv.exe";

    /// <summary>
    ///     The GeneralsOnline launcher, which serves both games from its own installation rather than the game folder.
    /// </summary>
    public const string GeneralsOnlineLauncherFileName = "genonline_launcher.exe";

    public const string RetailGameExecutableFileName = "generals.exe";

    public const string ZeroHourCommunityWorldBuilderExecutableFileName = "worldbuilderzh.exe";

    public const string GeneralsCommunityWorldBuilderExecutableFileName = "worldbuilderv.exe";

    public const string RetailWorldBuilderExecutableFileName = "WorldBuilder.exe";

    private static readonly IReadOnlyList<string> _generalsGameExecutableNames = Array.AsReadOnly<string>(
    [
        GeneralsCommunityExecutableFileName,
        RetailGameExecutableFileName
    ]);

    private static readonly IReadOnlyList<string> _zeroHourGameExecutableNames = Array.AsReadOnly<string>(
    [
        ZeroHourCommunityExecutableFileName,
        RetailGameExecutableFileName
    ]);

    private static readonly IReadOnlyList<string> _generalsWorldBuilderExecutableNames = Array.AsReadOnly<string>(
    [
        RetailWorldBuilderExecutableFileName,
        GeneralsCommunityWorldBuilderExecutableFileName
    ]);

    private static readonly IReadOnlyList<string> _zeroHourWorldBuilderExecutableNames = Array.AsReadOnly<string>(
    [
        RetailWorldBuilderExecutableFileName,
        ZeroHourCommunityWorldBuilderExecutableFileName
    ]);

    // Core engine archives that every retail, The First Decade, EA App, and Steam edition ships under these names.
    // Localized archives (English.big, AudioGermanZH.big, W3DEnglishZH.big), audio, speech, and music archives that
    // sit beside localized variants or depend on the install type, gensec.big copy protection, and patch-level
    // archives vary between editions and are deliberately excluded.
    private static readonly IReadOnlyList<string> _generalsArchiveNames = Array.AsReadOnly<string>(
    [
        "INI.big",
        "W3D.big",
        "Textures.big",
        "Terrain.big",
        "Window.big"
    ]);

    private static readonly IReadOnlyList<string> _zeroHourArchiveNames = Array.AsReadOnly<string>(
    [
        "INIZH.big",
        "W3DZH.big",
        "TexturesZH.big",
        "TerrainZH.big",
        "WindowZH.big"
    ]);

    /// <summary>
    ///     Gets the built-in game client executables for a managed game, led by the GeneralsOnline launcher, in launcher
    ///     display order.
    /// </summary>
    public static IReadOnlyList<string> GetBuiltInGameExecutablePaths(
        SupportedGame managedGame,
        string? generalsOnlineLauncherPath = null)
    {
        IReadOnlyList<string> gameFolderExecutableNames = PerGame.Select(
            managedGame,
            _generalsGameExecutableNames,
            _zeroHourGameExecutableNames,
            nameof(managedGame));
        string resolvedGeneralsOnlinePath = string.IsNullOrWhiteSpace(generalsOnlineLauncherPath)
            ? GeneralsOnlineLauncherFileName
            : generalsOnlineLauncherPath;
        return [resolvedGeneralsOnlinePath, .. gameFolderExecutableNames];
    }

    /// <summary>
    ///     Determines whether a file name identifies the GeneralsOnline launcher executable.
    /// </summary>
    public static bool IsGeneralsOnlineLauncherFileName(string? executableName)
    {
        return string.Equals(
            executableName,
            GeneralsOnlineLauncherFileName,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Gets the built-in World Builder executables accepted for a managed game, in launcher display order.
    /// </summary>
    public static IReadOnlyList<string> GetBuiltInWorldBuilderExecutableNames(SupportedGame managedGame)
    {
        return PerGame.Select(
            managedGame,
            _generalsWorldBuilderExecutableNames,
            _zeroHourWorldBuilderExecutableNames,
            nameof(managedGame));
    }

    /// <summary>
    ///     Gets the language-neutral core data archives that identify a managed game's installation root.
    /// </summary>
    public static IReadOnlyList<string> GetGameArchiveNames(SupportedGame managedGame)
    {
        return PerGame.Select(
            managedGame,
            _generalsArchiveNames,
            _zeroHourArchiveNames,
            nameof(managedGame));
    }

    /// <summary>
    ///     Normalizes a root-level Windows executable file name.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     Thrown when the value is not a safe root-level <c>.exe</c> file name.
    /// </exception>
    public static string NormalizeExecutableFileName(string? executableName)
    {
        string normalizedName = LexicalPath.NormalizePathSegment(
            executableName,
            nameof(executableName));
        if (!string.Equals(Path.GetExtension(normalizedName), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Executable file names must use the .exe extension.", nameof(executableName));
        }

        return normalizedName;
    }

    /// <summary>
    ///     Normalizes a game-root file name or a fully qualified executable path. Relative subpaths are not accepted.
    /// </summary>
    public static string NormalizeExecutablePath(string? executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        string trimmedPath = executablePath.Trim();
        if (!Path.IsPathFullyQualified(trimmedPath))
        {
            return NormalizeExecutableFileName(trimmedPath);
        }

        string fullPath = LexicalPath.NormalizeFullPath(trimmedPath);
        NormalizeExecutableFileName(Path.GetFileName(fullPath));
        return fullPath;
    }

    /// <summary>
    ///     Resolves a registered executable independently of deployment containment.
    /// </summary>
    public static string ResolveExecutablePath(string gameDirectory, string executablePath)
    {
        if (!TryResolveExecutablePath(gameDirectory, executablePath, out string fullPath))
        {
            throw new ArgumentException(
                "The GeneralsOnline launcher must be resolved from its own installation.",
                nameof(executablePath));
        }

        return fullPath;
    }

    /// <summary>
    ///     Resolves a registered executable when it has a resolvable game-folder or installation path.
    /// </summary>
    public static bool TryResolveExecutablePath(
        string gameDirectory,
        string executablePath,
        out string fullPath)
    {
        string normalizedPath = NormalizeExecutablePath(executablePath);
        // GeneralsOnline only runs from its own installation; never resolve an unrooted name inside the game folder.
        if (!Path.IsPathFullyQualified(normalizedPath) &&
            IsGeneralsOnlineLauncherFileName(normalizedPath))
        {
            fullPath = string.Empty;
            return false;
        }

        fullPath = LexicalPath.ResolvePath(gameDirectory, normalizedPath);
        return true;
    }

    /// <summary>
    ///     Keeps game-root executables portable when the deployment folder changes; other locations remain absolute.
    /// </summary>
    public static string NormalizeExecutableRegistration(string? gameDirectory, string executablePath)
    {
        string normalizedPath = NormalizeExecutablePath(executablePath);
        return !string.IsNullOrWhiteSpace(gameDirectory) &&
               Path.IsPathFullyQualified(normalizedPath) &&
               LexicalPath.AreEquivalent(Path.GetDirectoryName(normalizedPath), gameDirectory)
            ? Path.GetFileName(normalizedPath)
            : normalizedPath;
    }

    /// <summary>
    ///     Gets the launcher-owned per-title directory name for a supported game.
    /// </summary>
    internal static string GetGameDataFolderName(SupportedGame managedGame)
    {
        return PerGame.Select(
            managedGame,
            GeneralsDataFolderName,
            ZeroHourDataFolderName,
            nameof(managedGame));
    }
}
