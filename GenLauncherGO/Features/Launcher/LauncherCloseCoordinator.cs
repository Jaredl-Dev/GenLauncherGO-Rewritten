using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Controls;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Shared.Dialogs;
using GenLauncherGO.Shared.Localization;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Launcher;

/// <summary>
///     Owns how the launcher closes: whether active operations permit it, the restart it leads to, and the package
///     work it stops first.
/// </summary>
internal sealed class LauncherCloseCoordinator
{
    private readonly ILauncherDialogService _dialogService;
    private readonly LauncherLaunchCoordinator _launchCoordinator;

    private readonly ILogger<LauncherCloseCoordinator> _logger;

    private readonly LauncherPackageActivityService _packageActivityService;

    private readonly ILauncherStringLocalizer _stringLocalizer;

    public LauncherCloseCoordinator(
        LauncherLaunchCoordinator launchCoordinator,
        LauncherPackageActivityService packageActivityService,
        ILauncherDialogService dialogService,
        ILauncherStringLocalizer stringLocalizer,
        ILogger<LauncherCloseCoordinator> logger)
    {
        _launchCoordinator = launchCoordinator ?? throw new ArgumentNullException(nameof(launchCoordinator));
        _packageActivityService = packageActivityService ??
                                  throw new ArgumentNullException(nameof(packageActivityService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _launchCoordinator.PropertyChanged += LaunchCoordinator_PropertyChanged;
        _packageActivityService.ActivityChanged += PackageActivityService_ActivityChanged;
    }

    /// <summary>
    ///     Raised when launch or package activity changes and close safety should be reconsidered.
    /// </summary>
    public event EventHandler? ActiveOperationsChanged;

    /// <summary>
    ///     Gets the replacement path requested for application shutdown.
    /// </summary>
    public LauncherRestartKind RestartKind { get; private set; }

    /// <summary>
    ///     Determines whether all active operations permit the requested close behavior.
    /// </summary>
    public async Task<bool> CanCloseAsync(Window owner, LauncherCloseReason reason)
    {
        ArgumentNullException.ThrowIfNull(owner);

        return await CanCloseDuringActiveLaunchAsync(owner) &&
               await CanCloseDuringActivePackageActivityAsync(owner, reason);
    }

    /// <summary>
    ///     Gets whether a game launch or package activity makes a game switch or an automatic restart prompt unsafe.
    /// </summary>
    public bool HasActiveOperations => HasRunningOperations || _packageActivityService.IsActive;

    /// <summary>
    ///     Gets whether a game launch or package work is running, not counting a paused download.
    /// </summary>
    /// <remarks>
    ///     A paused download changes nothing until it is resumed, so work that can be held beside it need not wait.
    /// </remarks>
    public bool HasRunningOperations =>
        _launchCoordinator.IsLaunchInProgress ||
        _launchCoordinator.HasActiveProcess ||
        (_packageActivityService.IsActive && !_packageActivityService.IsDownloadPaused);

    /// <summary>
    ///     Records an application restart when active operations permit it, then closes the main window so shutdown can
    ///     start the replacement.
    /// </summary>
    /// <param name="owner">The main window, which also owns any blocking safety message.</param>
    /// <param name="restartKind">The replacement path shutdown should start.</param>
    /// <returns><see langword="true" /> when the restart was accepted and the window asked to close.</returns>
    public async Task<bool> TryRestartAsync(
        Window owner,
        LauncherRestartKind restartKind = LauncherRestartKind.Normal)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (restartKind == LauncherRestartKind.None)
        {
            throw new ArgumentOutOfRangeException(nameof(restartKind));
        }

        if (!await CanCloseAsync(owner, LauncherCloseReason.Restart))
        {
            return false;
        }

        RestartKind = restartKind;
        _logger.LogInformation("Closing the main window to restart the launcher with kind {RestartKind}.", restartKind);
        owner.Close();
        return true;
    }

    /// <summary>
    ///     Drops an accepted restart whose window stayed open, so a later ordinary exit does not restart.
    /// </summary>
    public void CancelRestart()
    {
        if (RestartKind == LauncherRestartKind.None)
        {
            return;
        }

        _logger.LogInformation("The launcher stayed open, so the {RestartKind} restart was canceled.", RestartKind);
        RestartKind = LauncherRestartKind.None;
    }

    /// <summary>
    ///     Suspends any in-flight download and waits for lifecycle-owned cleanup before the host may be disposed.
    /// </summary>
    /// <remarks>
    ///     Closing never discards a download. The transfer stops and its partial content stays on disk so the next
    ///     session can resume it; only an explicit cancel throws that content away.
    /// </remarks>
    public async Task PrepareForCloseAsync()
    {
        Task packageIdle = _packageActivityService.WaitForIdleAsync();
        Task<PackageDownloadResult>? activeDownload = _packageActivityService.ActiveDownloadTask;
        if (activeDownload != null)
        {
            _packageActivityService.RequestActiveDownloadSuspension();
            PackageDownloadResult result = await activeDownload;
            _logger.LogInformation(
                "Close-time package suspension reached terminal status {DownloadStatus}.",
                result.Status);
        }

        await packageIdle;
    }

    private void LaunchCoordinator_PropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName is nameof(LauncherLaunchCoordinator.IsLaunchInProgress) or
            nameof(LauncherLaunchCoordinator.HasActiveProcess))
        {
            ActiveOperationsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void PackageActivityService_ActivityChanged(object? sender, EventArgs eventArgs)
    {
        ActiveOperationsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Determines whether a launched game or background process permits closure.
    /// </summary>
    private async Task<bool> CanCloseDuringActiveLaunchAsync(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        if (!_launchCoordinator.IsLaunchInProgress &&
            !_launchCoordinator.HasActiveProcess)
        {
            return true;
        }

        bool processIsRunning = _launchCoordinator.HasActiveProcess;
        if (processIsRunning)
        {
            _logger.LogInformation("Launcher close was blocked because a launched process is still running.");
        }
        else
        {
            _logger.LogInformation("Launcher close was blocked because a launch workflow is still in progress.");
        }
        await _dialogService.ShowInfoAsync(
            new LauncherInfoDialogRequest(
                _stringLocalizer[processIsRunning
                    ? "RunningProcessCloseBlockedTitle"
                    : "LaunchCloseBlockedTitle"],
                _stringLocalizer[processIsRunning
                    ? "RunningProcessCloseBlockedDetails"
                    : "LaunchCloseBlockedDetails"]),
            owner);
        return false;
    }

    /// <summary>
    ///     Determines whether active package work or downloads permit closure.
    /// </summary>
    private async Task<bool> CanCloseDuringActivePackageActivityAsync(
        Window owner,
        LauncherCloseReason reason)
    {
        ArgumentNullException.ThrowIfNull(owner);

        if (!_packageActivityService.IsActive)
        {
            return true;
        }

        // A paused download is already stopped and its partial content is kept across the close, so there is
        // nothing to warn about. An actively transferring one still gets a heads-up that closing will stop it.
        if (reason != LauncherCloseReason.Restart && _packageActivityService.IsDownloadPaused)
        {
            _logger.LogInformation(
                "Launcher close proceeded during paused package activity {ActivityName}; its progress is kept.",
                _packageActivityService.ActiveDisplayName);
            return true;
        }

        if (reason == LauncherCloseReason.Restart)
        {
            _logger.LogInformation(
                "Launcher restart was blocked during package activity {ActivityName}.",
                _packageActivityService.ActiveDisplayName);
            await _dialogService.ShowInfoAsync(
                new LauncherInfoDialogRequest(
                    _stringLocalizer["RestartBlockedTitle"],
                    string.Format(CultureInfo.CurrentCulture,
                        _stringLocalizer["RestartBlockedActiveOperation"],
                        _packageActivityService.ActiveDisplayName)),
                owner);
            return false;
        }

        bool confirmed = await _dialogService.ShowWarningConfirmationAsync(
            new LauncherInfoDialogRequest(
                _stringLocalizer["PackageActivityInProgress"],
                string.Format(CultureInfo.CurrentCulture,
                    _stringLocalizer["ClosePackageActivityDetails"],
                    _packageActivityService.ActiveDisplayName)),
            _stringLocalizer["CloseAnyway"],
            owner);
        _logger.LogInformation(
            "Launcher close requested during package activity {ActivityName}. Confirmed: {Confirmed}.",
            _packageActivityService.ActiveDisplayName,
            confirmed);
        return confirmed;
    }
}
