using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Settings.Installations;

/// <summary>
///     Validates selected game directories and discovers candidates from the Windows registry.
/// </summary>
internal sealed class WindowsGameInstallationService
{
    // Zero Hour wins when one physical directory satisfies both games, so discovery never assigns the same
    // installation to both titles and containing-installation detection stays deterministic.
    private static readonly SupportedGame[] _gamesInDetectionPriorityOrder =
    [
        SupportedGame.ZeroHour,
        SupportedGame.Generals
    ];

    private readonly ILogger<WindowsGameInstallationService> _logger;

    private readonly IGameInstallationRegistry _registry;

    public WindowsGameInstallationService(
        IGameInstallationRegistry registry,
        ILogger<WindowsGameInstallationService> logger)
    {
        _registry = registry;
        _logger = logger;
    }

    /// <summary>
    ///     Finds the supported game whose root, identified by its core data archives, is at or above the launcher
    ///     executable directory, or returns <see langword="null" /> for a standalone launcher.
    /// </summary>
    public SupportedGame? FindContainingGame(string executableDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executableDirectory);

        string canonicalExecutablePath = PhysicalDirectoryPath.ResolveExisting(executableDirectory);
        for (DirectoryInfo? directory = new(canonicalExecutablePath);
             directory is not null;
             directory = directory.Parent)
        {
            foreach (SupportedGame game in _gamesInDetectionPriorityOrder)
            {
                if (HasGameArchive(game, directory.FullName))
                {
                    return game;
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Validates that one selected deployment root is an existing safe game directory containing at least one of the
    ///     game's core data archives, and whose relationship to the launcher is allowed. Executable selection is
    ///     independent of this directory.
    /// </summary>
    public GameInstallationValidationResult Validate(
        SupportedGame game,
        string? directory,
        string executableDirectory)
    {
        PerGame.EnsureSupported(game, nameof(game));
        ArgumentException.ThrowIfNullOrWhiteSpace(executableDirectory);

        if (string.IsNullOrWhiteSpace(directory))
        {
            return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathMissing);
        }

        string candidatePath;
        try
        {
            string selectedDirectory = directory.Trim().Trim('"').Trim();
            if (string.IsNullOrWhiteSpace(selectedDirectory))
            {
                return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathMissing);
            }

            if (!Path.IsPathFullyQualified(selectedDirectory))
            {
                return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathUnavailable);
            }

            candidatePath = LexicalPath.NormalizeFullPath(selectedDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathUnavailable);
        }

        if (!Directory.Exists(candidatePath))
        {
            return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.DirectoryNotFound);
        }

        try
        {
            FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
                candidatePath,
                "Game installation paths");
            FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
                executableDirectory,
                "Launcher paths");
        }
        catch (InvalidDataException)
        {
            return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.UnsafeFileSystemPath);
        }
        catch (Exception exception) when (
            exception is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            _logger.LogWarning(
                exception,
                "A {SupportedGame} installation candidate path could not be safely inspected.",
                game);
            return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathUnavailable);
        }

        try
        {
            string canonicalGamePath = PhysicalDirectoryPath.ResolveExisting(candidatePath);
            string canonicalExecutablePath = PhysicalDirectoryPath.ResolveExisting(executableDirectory);
            if (LexicalPath.IsPathInDirectory(canonicalExecutablePath, canonicalGamePath))
            {
                return GameInstallationValidationResult.Invalid(
                    GameInstallationValidationFailure.LauncherLocationOverlapsGame);
            }

            string sharedDataPath = Path.Combine(
                canonicalExecutablePath,
                LauncherFileSystemLayout.LauncherDataFolderName);
            if (LexicalPath.IsPathInDirectory(canonicalGamePath, sharedDataPath))
            {
                return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.UnsafeFileSystemPath);
            }

            if (!HasGameArchive(game, canonicalGamePath))
            {
                return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.GameArchivesNotFound);
            }

            return GameInstallationValidationResult.Valid(canonicalGamePath);
        }
        catch (Exception exception) when (
            exception is ArgumentException or IOException or NotSupportedException or
                UnauthorizedAccessException or Win32Exception)
        {
            _logger.LogWarning(
                exception,
                "A {SupportedGame} installation candidate could not be safely inspected.",
                game);
            return GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathUnavailable);
        }
    }

    /// <summary>
    ///     Validates and canonicalizes the complete supported installation set.
    /// </summary>
    public LauncherInstallationsValidationResult ValidateInstallations(
        LauncherInstallations installations,
        string executableDirectory)
    {
        return LauncherInstallationsValidationResult.Create(
            installations,
            Validate(SupportedGame.Generals, installations.Generals, executableDirectory),
            Validate(SupportedGame.ZeroHour, installations.ZeroHour, executableDirectory));
    }

    /// <summary>
    ///     Retains valid configured paths and fills only missing or invalid paths from trusted registry views.
    /// </summary>
    public LauncherInstallations DiscoverValidInstallations(
        LauncherInstallations current,
        string executableDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executableDirectory);

        LauncherInstallations discovered = current;
        var configuredPaths = new Dictionary<SupportedGame, GameInstallationValidationResult>();
        foreach (SupportedGame game in _gamesInDetectionPriorityOrder)
        {
            configuredPaths.Add(game, Validate(game, current.GetPath(game), executableDirectory));
        }

        // Reserve both user choices before filling gaps, including a later game's configured parent or child folder.
        var occupiedPhysicalPaths = configuredPaths.Values
            .Where(result => result.IsValid)
            .Select(result => result.CanonicalPath!)
            .ToList();
        foreach (SupportedGame game in _gamesInDetectionPriorityOrder)
        {
            if (configuredPaths[game].IsValid)
            {
                continue;
            }

            foreach (string candidate in _registry.ReadCandidates(game))
            {
                GameInstallationValidationResult candidateResult =
                    Validate(game, candidate, executableDirectory);
                if (!candidateResult.IsValid)
                {
                    continue;
                }

                if (occupiedPhysicalPaths.Any(path => LexicalPath.AreOverlapping(path, candidateResult.CanonicalPath)))
                {
                    continue;
                }

                occupiedPhysicalPaths.Add(candidateResult.CanonicalPath!);
                discovered = discovered.WithPath(game, candidateResult.CanonicalPath);
                _logger.LogInformation("Discovered a valid {SupportedGame} installation.", game);
                break;
            }
        }

        return discovered;
    }

    // Any one core archive identifies the game. Deployment backs up and replaces game-root files one at a time, so an
    // interrupted launch can leave a single archive missing; recovery restores it only after this folder validates.
    private static bool HasGameArchive(SupportedGame game, string directory)
    {
        return LauncherFileSystemLayout.GetGameArchiveNames(game)
            .Any(archiveName => File.Exists(Path.Combine(directory, archiveName)));
    }
}
