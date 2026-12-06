using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using GenLauncherGO.Features.Integrity;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Settings;
using GenLauncherGO.Features.Startup;
using GenLauncherGO.Features.Updating;
using GenLauncherGO.Shared.Dialogs;
using GenLauncherGO.Shared.Localization;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Launching;

/// <summary>
///     Coordinates launch verification, deployment preparation, process launch, and cleanup for the launcher UI.
/// </summary>
internal sealed class LauncherLaunchCoordinator : ObservableObject
{
    private readonly IGameProcessLauncher _gameProcessLauncher;

    private readonly LaunchContentIntegrityCoordinator _launchContentIntegrityCoordinator;

    private readonly ILaunchPreparationService _launchPreparationService;

    private readonly ILauncherDialogService _launcherDialogService;

    private readonly ILauncherPreferencesService _launcherPreferencesService;

    private readonly ILogger<LauncherLaunchCoordinator> _logger;

    private readonly LauncherPackageActivityService _packageActivityService;

    private readonly LauncherRuntimePathContext _runtimePaths;

    private readonly ILauncherStringLocalizer _stringLocalizer;

    private IGameProcessLaunchOperation? _activeProcessLaunch;

    private LauncherLaunchRequest? _activeProcessRequest;

    private bool _isGameRunning;

    private bool _isLaunchVerificationRunning;

    private bool _isWorldBuilderRunning;

    public LauncherLaunchCoordinator(
        ILauncherPreferencesService launcherPreferencesService,
        ILaunchPreparationService launchPreparationService,
        IGameProcessLauncher gameProcessLauncher,
        LaunchContentIntegrityCoordinator launchContentIntegrityCoordinator,
        LauncherPackageActivityService packageActivityService,
        LauncherRuntimePathContext runtimePaths,
        ILauncherStringLocalizer stringLocalizer,
        ILauncherDialogService launcherDialogService,
        ILogger<LauncherLaunchCoordinator> logger)
    {
        _launcherPreferencesService = launcherPreferencesService ??
                                      throw new ArgumentNullException(nameof(launcherPreferencesService));
        _launchPreparationService = launchPreparationService ??
                                    throw new ArgumentNullException(nameof(launchPreparationService));
        _gameProcessLauncher = gameProcessLauncher ?? throw new ArgumentNullException(nameof(gameProcessLauncher));
        _launchContentIntegrityCoordinator = launchContentIntegrityCoordinator ??
                                             throw new ArgumentNullException(
                                                 nameof(launchContentIntegrityCoordinator));
        _packageActivityService =
            packageActivityService ?? throw new ArgumentNullException(nameof(packageActivityService));
        _runtimePaths = runtimePaths ?? throw new ArgumentNullException(nameof(runtimePaths));
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _launcherDialogService =
            launcherDialogService ?? throw new ArgumentNullException(nameof(launcherDialogService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsPreparingLaunch { get; private set; }

    public bool HasActiveProcess => _activeProcessLaunch != null;

    public bool IsLaunchInProgress => _isGameRunning || _isWorldBuilderRunning;

    public string? ActiveTargetDisplayName => _activeProcessRequest?.TargetDisplayName;

    public string? ActiveExecutableDisplayName => _activeProcessRequest?.ExecutableDisplayName;

    public bool ShouldHideLauncherWindow { get; private set; }

    /// <summary>
    ///     Force closes the launched process and every process it started.
    /// </summary>
    public bool ForceCloseActiveProcess()
    {
        IGameProcessLaunchOperation? activeProcessLaunch = _activeProcessLaunch;
        if (activeProcessLaunch == null)
        {
            return false;
        }

        activeProcessLaunch.ForceClose();
        return true;
    }

    /// <summary>
    ///     Verifies content, prepares deployment, tracks the launched processes, and cleans up afterward.
    /// </summary>
    public async Task<bool> LaunchAsync(
        LauncherLaunchRequest request,
        IReadOnlyList<ILaunchContentIntegrityProgressTarget> activeProgressTargets,
        Window owner,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(activeProgressTargets);
        ArgumentNullException.ThrowIfNull(owner);

        if (!await TryBeginLaunchAsync(request))
        {
            return false;
        }

        try
        {
            LauncherPaths launchPaths = _runtimePaths.ActivePaths;
            return await LaunchCoreAsync(
                request,
                activeProgressTargets,
                owner,
                launchPaths,
                cancellationToken);
        }
        finally
        {
            EndLaunch(request.TargetKind);
        }
    }

    /// <summary>
    ///     Marks the requested launch target as running when no conflicting launch workflow is active.
    /// </summary>
    private async Task<bool> TryBeginLaunchAsync(LauncherLaunchRequest request)
    {
        if (_isLaunchVerificationRunning)
        {
            await ShowErrorAsync(_stringLocalizer["LaunchAborted"], _stringLocalizer["LaunchVerificationRunning"]);
            _logger.LogInformation("Launch was blocked because launch verification is already running.");
            return false;
        }

        await _packageActivityService.ReleasePausedDownloadAsync();

        if (_packageActivityService.IsActive)
        {
            await ShowErrorAsync(
                _stringLocalizer["LaunchAborted"],
                string.Format(
                    CultureInfo.CurrentCulture,
                    _stringLocalizer["InstallInProgress"],
                    _packageActivityService.ActiveDisplayName));
            _logger.LogInformation(
                "Launch was blocked by active package activity for {ActiveDisplayName}.",
                _packageActivityService.ActiveDisplayName);
            return false;
        }

        if (request.TargetKind == GameLaunchTargetKind.GameClient)
        {
            if (_isGameRunning)
            {
                await ShowErrorAsync(_stringLocalizer["LaunchAborted"], _stringLocalizer["GameRunning"]);
                _logger.LogInformation("Game client launch was blocked because the game is already running.");
                return false;
            }

            if (request.UseGeneralsOnline && IsGeneralsOnlineLauncherRunning())
            {
                await ShowErrorAsync(
                    _stringLocalizer["LaunchAborted"],
                    _stringLocalizer["GeneralsOnlineLauncherRunning"]);
                _logger.LogInformation("GeneralsOnline launch was blocked because its launcher is already open.");
                return false;
            }

            _isGameRunning = true;
            OnPropertyChanged(nameof(IsLaunchInProgress));
            return true;
        }

        if (_isWorldBuilderRunning)
        {
            await ShowErrorAsync(_stringLocalizer["LaunchAborted"], _stringLocalizer["WorldBuilderRunning"]);
            _logger.LogInformation("World Builder launch was blocked because World Builder is already running.");
            return false;
        }

        _isWorldBuilderRunning = true;
        OnPropertyChanged(nameof(IsLaunchInProgress));
        return true;
    }

    /// <summary>
    ///     Determines whether a GeneralsOnline launcher is already open.
    /// </summary>
    /// <remarks>
    ///     Starting a second one only brings the open window to the front and exits, dropping every argument. The selected
    ///     content would be deployed and cleaned up again within a second, while the user plays from the open launcher.
    /// </remarks>
    private static bool IsGeneralsOnlineLauncherRunning()
    {
        Process[] processes = Process.GetProcessesByName(
            Path.GetFileNameWithoutExtension(LauncherFileSystemLayout.GeneralsOnlineLauncherFileName));
        foreach (Process process in processes)
        {
            process.Dispose();
        }

        return processes.Length > 0;
    }

    private async Task<bool> LaunchCoreAsync(
        LauncherLaunchRequest request,
        IReadOnlyList<ILaunchContentIntegrityProgressTarget> activeProgressTargets,
        Window owner,
        LauncherPaths launchPaths,
        CancellationToken cancellationToken)
    {
        bool readyToLaunch = await EnsureReadyToLaunchAsync(
            request,
            activeProgressTargets,
            owner,
            cancellationToken);
        if (!readyToLaunch)
        {
            _logger.LogInformation("Launch stopped because content integrity verification did not approve it.");
            return false;
        }

        bool gameCanBeStarted = await PrepareGameAsync(request, launchPaths, cancellationToken);
        if (!gameCanBeStarted)
        {
            await ShowIncorrectInstallationMessageAsync();
            await CleanupDeploymentAsync(launchPaths, cancellationToken);
            _logger.LogInformation("Launch stopped because game preparation failed.");
            return false;
        }

        return await RunPreparedProcessAsync(request, launchPaths, cancellationToken);
    }

    /// <summary>
    ///     Verifies selected launch content and resolves integrity issues when the user confirms.
    /// </summary>
    private async Task<bool> EnsureReadyToLaunchAsync(
        LauncherLaunchRequest request,
        IReadOnlyList<ILaunchContentIntegrityProgressTarget> activeProgressTargets,
        Window owner,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _isLaunchVerificationRunning = true;
        try
        {
            return await _launchContentIntegrityCoordinator.EnsureReadyToLaunchAsync(
                request.ActiveVersions,
                activeProgressTargets,
                owner);
        }
        finally
        {
            _isLaunchVerificationRunning = false;
        }
    }

    private async Task<bool> PrepareGameAsync(
        LauncherLaunchRequest request,
        LauncherPaths launchPaths,
        CancellationToken cancellationToken)
    {
        SetPreparingLaunch(true);
        try
        {
            return await Task.Run(
                () => _launchPreparationService.Prepare(
                    new LaunchPreparationRequest(
                        launchPaths,
                        request.ActiveVersions,
                        ShouldDisableBaseGameScriptFiles(request)),
                    cancellationToken),
                cancellationToken);
        }
        finally
        {
            SetPreparingLaunch(false);
        }
    }

    /// <summary>
    ///     Launches the prepared target process and cleans deployment state after it exits.
    /// </summary>
    private async Task<bool> RunPreparedProcessAsync(
        LauncherLaunchRequest request,
        LauncherPaths launchPaths,
        CancellationToken cancellationToken)
    {
        LauncherPreferences preferences = _launcherPreferencesService.Current;
        bool hideLauncherWhileRunning = preferences.Shared.HideLauncherAfterGameStart;
        IGameProcessLaunchOperation? operation = null;

        if (hideLauncherWhileRunning)
        {
            SetShouldHideLauncherWindow(true);
        }

        try
        {
            operation = await _gameProcessLauncher.StartAsync(
                CreateGameLaunchRequest(request, preferences, launchPaths),
                CancellationToken.None);
            _activeProcessLaunch = operation;
            _activeProcessRequest = request;
            NotifyActiveProcessStateChanged();

            return await operation.Completion;
        }
        finally
        {
            try
            {
                await CleanupDeploymentAsync(launchPaths, cancellationToken);
            }
            finally
            {
                if (ReferenceEquals(_activeProcessLaunch, operation))
                {
                    _activeProcessLaunch = null;
                    _activeProcessRequest = null;
                    NotifyActiveProcessStateChanged();
                }

                if (hideLauncherWhileRunning)
                {
                    SetShouldHideLauncherWindow(false);
                }
            }
        }
    }

    private static GameLaunchRequest CreateGameLaunchRequest(
        LauncherLaunchRequest request,
        LauncherPreferences preferences,
        LauncherPaths launchPaths)
    {
        LauncherGamePreferences gamePreferences = preferences.Games.Get(launchPaths.Game);
        string executablePath = LauncherFileSystemLayout.ResolveExecutablePath(
            launchPaths.GameDirectory,
            request.ExecutablePath);
        if (request.TargetKind == GameLaunchTargetKind.WorldBuilder)
        {
            return GameLaunchRequest.ForWorldBuilder(
                executablePath,
                gamePreferences.WorldBuilderArguments);
        }

        string gameArguments = gamePreferences.GameArguments;
        if (request.UseGeneralsOnline)
        {
            gameArguments = CreateGeneralsOnlineArguments(request, launchPaths.Game, gameArguments);
        }

        return GameLaunchRequest.ForGameClient(
            executablePath,
            gameArguments);
    }

    /// <summary>
    ///     Builds the GeneralsOnline launcher command line: its own switch that selects the managed game, followed by the
    ///     game arguments it forwards to the client.
    /// </summary>
    private static string CreateGeneralsOnlineArguments(
        LauncherLaunchRequest request,
        SupportedGame game,
        string gameArguments)
    {
        List<string> arguments =
        [
            LauncherGameArgumentService.GeneralsOnlineGameArgument,
            GetGeneralsOnlineGameName(game)
        ];

        // The GeneralsOnline launcher applies its own windowed or fullscreen setting.
        string clientArguments = LauncherGameArgumentService.SetArgumentEnabled(
            gameArguments,
            LauncherGameArgumentService.WindowedArgument,
            false);
        if (!string.IsNullOrWhiteSpace(clientArguments))
        {
            arguments.Add(clientArguments);
        }

        // Last, so this overlay wins over any data pack list in the user's own arguments.
        if (ShouldDisableBaseGameScriptFiles(request))
        {
            arguments.Add(LauncherGameArgumentService.GeneralsOnlineWithoutCommunityDataPatchArgument);
        }

        return string.Join(' ', arguments);
    }

    private static bool ShouldDisableBaseGameScriptFiles(LauncherLaunchRequest request)
    {
        return request.ActiveVersions.Any(version => version.ModificationType == ModificationType.Mod);
    }

    /// <summary>
    ///     Gets the name GeneralsOnline gives a game, both in its <c>--game</c> switch and in its game folder settings.
    /// </summary>
    private static string GetGeneralsOnlineGameName(SupportedGame game)
    {
        return PerGame.Select(game, "generals", "zerohour", nameof(game));
    }

    /// <summary>
    ///     Cleans deployment state after a launch attempt or preparation failure.
    /// </summary>
    private async Task CleanupDeploymentAsync(
        LauncherPaths launchPaths,
        CancellationToken cancellationToken)
    {
        bool succeeded = await Task.Run(
            () => _launchPreparationService.Cleanup(launchPaths, cancellationToken),
            cancellationToken);
        if (!succeeded)
        {
            _logger.LogWarning("Launch deployment cleanup did not complete successfully.");
        }
    }

    private void EndLaunch(GameLaunchTargetKind targetKind)
    {
        if (targetKind == GameLaunchTargetKind.GameClient)
        {
            _isGameRunning = false;
        }
        else
        {
            _isWorldBuilderRunning = false;
        }

        OnPropertyChanged(nameof(IsLaunchInProgress));
    }

    private Task ShowErrorAsync(string mainMessage, string detailMessage)
    {
        return _launcherDialogService.ShowErrorAsync(
            new LauncherInfoDialogRequest(mainMessage, detailMessage));
    }

    private Task ShowIncorrectInstallationMessageAsync()
    {
        return _launcherDialogService.ShowErrorAsync(
            new LauncherInfoDialogRequest(
                _stringLocalizer["FilesCorrupted"],
                _stringLocalizer["Reinstall"],
                15D));
    }

    private void SetPreparingLaunch(bool isPreparingLaunch)
    {
        if (IsPreparingLaunch == isPreparingLaunch)
        {
            return;
        }

        IsPreparingLaunch = isPreparingLaunch;
        OnPropertyChanged(nameof(IsPreparingLaunch));
    }

    private void SetShouldHideLauncherWindow(bool shouldHideLauncherWindow)
    {
        if (ShouldHideLauncherWindow == shouldHideLauncherWindow)
        {
            return;
        }

        ShouldHideLauncherWindow = shouldHideLauncherWindow;
        OnPropertyChanged(nameof(ShouldHideLauncherWindow));
    }

    private void NotifyActiveProcessStateChanged()
    {
        OnPropertyChanged(nameof(HasActiveProcess));
        OnPropertyChanged(nameof(ActiveTargetDisplayName));
        OnPropertyChanged(nameof(ActiveExecutableDisplayName));
    }
}
