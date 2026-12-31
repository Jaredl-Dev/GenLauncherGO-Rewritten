using System;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Features.Launching.Deployment;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Shared.Dialogs;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Runtime;
using GenLauncherGO.Shared.Themes;

namespace GenLauncherGO.Features.Startup;

/// <summary>
///     Coordinates launcher initialization before the main window opens.
/// </summary>
internal sealed class InitWindowViewModel
{
    private readonly ILauncherContentCatalog _catalog;
    private readonly GameFolderWriteAccess _gameFolderWriteAccess;

    private readonly ILaunchPreparationService _launchPreparationService;

    private readonly LauncherRuntimeContext _runtimeContext;

    private readonly IStartupDialogService _startupDialogService;

    private readonly ILauncherStringLocalizer _stringLocalizer;

    public InitWindowViewModel(
        ILaunchPreparationService launchPreparationService,
        GameFolderWriteAccess gameFolderWriteAccess,
        ILauncherContentCatalog catalog,
        LauncherRuntimeContext runtimeContext,
        ILauncherStringLocalizer stringLocalizer,
        IStartupDialogService startupDialogService)
    {
        _launchPreparationService = launchPreparationService ??
                                    throw new ArgumentNullException(nameof(launchPreparationService));
        _gameFolderWriteAccess = gameFolderWriteAccess ??
                                 throw new ArgumentNullException(nameof(gameFolderWriteAccess));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _runtimeContext = runtimeContext ?? throw new ArgumentNullException(nameof(runtimeContext));
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _startupDialogService = startupDialogService ?? throw new ArgumentNullException(nameof(startupDialogService));
    }

    /// <summary>
    ///     Occurs when launcher startup has completed and the main window can be shown.
    /// </summary>
    public event EventHandler? StartupCompleted;

    /// <summary>
    ///     Occurs when startup cancellation requires application shutdown.
    /// </summary>
    public event EventHandler? ShutdownRequested;

    /// <summary>
    ///     Runs startup preparation and raises completion events for the owning view.
    /// </summary>
    /// <returns>A task that completes when startup has either completed or aborted.</returns>
    public async Task StartAsync()
    {
        if (await PrepareLauncherAsync())
        {
            StartupCompleted?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            ShutdownRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    ///     Prepares the game folders and the launcher theme, then loads the content catalog.
    /// </summary>
    /// <returns><see langword="false" /> when the user stopped startup.</returns>
    public async Task<bool> PrepareLauncherAsync()
    {
        LauncherPaths paths = _runtimeContext.LauncherPaths;
        _runtimeContext.Colors = LauncherThemePresets.Create(paths.Game);

        await Task.Run(() => LauncherDirectories.PrepareGameDirectories(paths, true));

        // Recovery writes to the game folder, so a folder the launcher cannot change must stop startup before it.
        if (!await RetryUntilSucceededAsync(
                () => _gameFolderWriteAccess.EnsureWritableAsync(paths, CancellationToken.None),
                _stringLocalizer["GameFolderAccessDenied"],
                GameFolderWriteAccess.DescribeAccessDenied(_stringLocalizer, paths)))
        {
            return false;
        }

        if (!await RetryUntilSucceededAsync(
                () => RecoverDeploymentAsync(paths),
                "GenLauncherGO",
                _stringLocalizer["DeploymentRecoveryFailed"]))
        {
            return false;
        }

        _runtimeContext.GameFolderRecovered = true;

        await _catalog.InitDataAsync(paths, CancellationToken.None);

        if (_catalog.RepositoryModificationNames == null)
        {
            await _startupDialogService.ShowMessageAsync(
                _stringLocalizer["Info"],
                _stringLocalizer["CannotConnect"]);
        }

        return true;
    }

    /// <summary>
    ///     Repeats a startup step until it succeeds, or until the user cancels its Retry/Cancel warning and stops startup.
    /// </summary>
    /// <returns><see langword="false" /> when the user stopped startup.</returns>
    private async Task<bool> RetryUntilSucceededAsync(Func<Task<bool>> step, string title, string message)
    {
        while (!await step())
        {
            if (!await _startupDialogService.ShowRetryCancelWarningAsync(title, message))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Attempts to recover from incomplete launch deployment state.
    /// </summary>
    /// <returns><see langword="true" /> when recovery succeeded.</returns>
    private Task<bool> RecoverDeploymentAsync(LauncherPaths paths)
    {
        return Task.Run(() =>
        {
            return _launchPreparationService.Recover(
                paths,
                CancellationToken.None);
        });
    }
}
