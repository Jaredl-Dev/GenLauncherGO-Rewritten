using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using GenLauncherGO.Features.Startup;
using GenLauncherGO.Shared.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace GenLauncherGO.Features.Launching;

/// <summary>
///     Discovers Windows game and World Builder executables through file-system probes, and the GeneralsOnline launcher
///     through the registry entry of its installation.
/// </summary>
internal sealed class WindowsGameExecutableDiscoveryService : IGameExecutableDiscoveryService
{
    /// <summary>
    ///     The per-user uninstall entry that the GeneralsOnline installer writes for its launcher's folder.
    /// </summary>
    private const string GeneralsOnlineUninstallKeyName =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GeneralsOnline";

    private const string GeneralsOnlineInstallLocationValueName = "InstallLocation";

    private readonly ILogger<WindowsGameExecutableDiscoveryService> _logger;
    private readonly Func<string?> _readGeneralsOnlineInstallLocation;
    private readonly LauncherRuntimePathContext _runtimePathContext;

    public WindowsGameExecutableDiscoveryService(
        LauncherRuntimePathContext runtimePathContext,
        ILogger<WindowsGameExecutableDiscoveryService> logger)
        : this(runtimePathContext, logger, ReadGeneralsOnlineInstallLocation)
    {
    }

    internal WindowsGameExecutableDiscoveryService(
        LauncherRuntimePathContext runtimePathContext,
        ILogger<WindowsGameExecutableDiscoveryService> logger,
        Func<string?> readGeneralsOnlineInstallLocation)
    {
        _runtimePathContext = runtimePathContext ?? throw new ArgumentNullException(nameof(runtimePathContext));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _readGeneralsOnlineInstallLocation = readGeneralsOnlineInstallLocation ??
                                             throw new ArgumentNullException(nameof(readGeneralsOnlineInstallLocation));
    }

    public IReadOnlyList<BuiltInExecutable> GetGameClients()
    {
        LauncherPaths paths = _runtimePathContext.ActivePaths;
        IReadOnlyList<string> gameFolderExecutableNames =
            LauncherFileSystemLayout.GetBuiltInGameExecutableNames(paths.Game);

        // GeneralsOnline is listed only from its installation. A file of the same name in the game folder is most
        // likely another program, which must not receive GeneralsOnline's arguments.
        string? generalsOnlineLauncherPath = ResolveGeneralsOnlineLauncherPath();
        return Discover(
            generalsOnlineLauncherPath == null
                ? gameFolderExecutableNames
                : [generalsOnlineLauncherPath, .. gameFolderExecutableNames],
            paths);
    }

    public IReadOnlyList<BuiltInExecutable> GetWorldBuilders()
    {
        LauncherPaths paths = _runtimePathContext.ActivePaths;
        return Discover(
            LauncherFileSystemLayout.GetBuiltInWorldBuilderExecutableNames(paths.Game),
            paths);
    }

    public bool IsExecutableAvailable(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        LauncherPaths paths = _runtimePathContext.ActivePaths;
        return IsExecutableAvailable(executablePath, paths);
    }

    /// <summary>
    ///     Probes one executable against an immutable active-path snapshot.
    /// </summary>
    private bool IsExecutableAvailable(
        string executablePath,
        LauncherPaths paths)
    {
        try
        {
            string fullPath = LauncherFileSystemLayout.ResolveExecutablePath(paths.GameDirectory, executablePath);
            return File.Exists(fullPath) &&
                   !FileSystemPathSafety.ExistingPathChainContainsReparsePoint(fullPath, "Executable paths");
        }
        catch (Exception exception) when (
            exception is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            _logger.LogWarning(
                exception,
                "Could not inspect executable availability for {ExecutableName}.",
                Path.GetFileName(executablePath));
            return false;
        }
    }

    private IReadOnlyList<BuiltInExecutable> Discover(
        IReadOnlyList<string> executablePaths,
        LauncherPaths paths)
    {
        var executables = new List<BuiltInExecutable>(executablePaths.Count);
        foreach (string executablePath in executablePaths)
        {
            executables.Add(new BuiltInExecutable(
                executablePath,
                IsExecutableAvailable(executablePath, paths)));
        }

        return executables;
    }

    /// <summary>
    ///     Finds the GeneralsOnline launcher in its installation folder.
    /// </summary>
    /// <returns>The launcher path, or <see langword="null" /> without a valid installation entry.</returns>
    private string? ResolveGeneralsOnlineLauncherPath()
    {
        string? installLocation = _readGeneralsOnlineInstallLocation()?.Trim();
        if (string.IsNullOrEmpty(installLocation) || !Path.IsPathFullyQualified(installLocation))
        {
            return null;
        }

        try
        {
            return LexicalPath.ResolvePath(installLocation, LauncherFileSystemLayout.GeneralsOnlineLauncherFileName);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            _logger.LogWarning(exception, "The GeneralsOnline installation location is not a valid path.");
            return null;
        }
    }

    private static string? ReadGeneralsOnlineInstallLocation()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(GeneralsOnlineUninstallKeyName, false);
            return key?.GetValue(GeneralsOnlineInstallLocationValueName) as string;
        }
        catch (Exception exception) when (
            exception is IOException or SecurityException or UnauthorizedAccessException)
        {
            // GeneralsOnline is optional; an unreadable entry leaves it out of the list.
            return null;
        }
    }
}
