using System;
using System.Threading;
using GenLauncherGO.Features.Launching.Deployment;
using GenLauncherGO.Features.Updating.AppUpdate;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Startup;

/// <summary>
///     Completes shutdown cleanup once and starts an accepted replacement process only after releasing the
///     single-instance guard.
/// </summary>
/// <remarks>
///     An application update or administrator restart that cannot start falls back to a normal restart, so the user
///     is not left without a launcher.
/// </remarks>
internal sealed class LauncherShutdownCoordinator
{
    private readonly ILauncherHostEnvironmentService _hostEnvironmentService;
    private readonly ILauncherApplicationUpdateService _applicationUpdateService;
    private readonly ILaunchPreparationService _launchPreparationService;
    private readonly ILogger<LauncherShutdownCoordinator> _logger;
    private readonly LauncherRuntimeContext _runtimeContext;
    private bool _shutdownCompleted;

    public LauncherShutdownCoordinator(
        ILaunchPreparationService launchPreparationService,
        LauncherRuntimeContext runtimeContext,
        ILauncherHostEnvironmentService hostEnvironmentService,
        ILauncherApplicationUpdateService applicationUpdateService,
        ILogger<LauncherShutdownCoordinator> logger)
    {
        _launchPreparationService = launchPreparationService ??
                                    throw new ArgumentNullException(nameof(launchPreparationService));
        _runtimeContext = runtimeContext ?? throw new ArgumentNullException(nameof(runtimeContext));
        _hostEnvironmentService = hostEnvironmentService ??
                                  throw new ArgumentNullException(nameof(hostEnvironmentService));
        _applicationUpdateService = applicationUpdateService ??
                                    throw new ArgumentNullException(nameof(applicationUpdateService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Restores transient game-folder state, then releases the process guard and restarts when requested.
    /// </summary>
    public void Shutdown(
        LauncherRestartKind restartKind,
        Action releaseSingleInstance)
    {
        if (_shutdownCompleted)
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(releaseSingleInstance);

        _shutdownCompleted = true;
        if (_runtimeContext.GameFolderRecovered)
        {
            Cleanup(_runtimeContext.LauncherPaths);
        }
        else
        {
            _logger.LogInformation(
                "Left the {Game} folder unchanged because startup stopped before recovering it.",
                _runtimeContext.CurrentlyManagedGame);
        }

        _logger.LogInformation(
            "Launcher shutdown cleanup finished. Restart requested: {RestartRequested}.",
            restartKind != LauncherRestartKind.None);
        if (restartKind == LauncherRestartKind.None)
        {
            return;
        }

        releaseSingleInstance();
        if (restartKind == LauncherRestartKind.ApplicationUpdate)
        {
            if (_applicationUpdateService.TryHandoffToUpdateAndRestart())
            {
                _logger.LogInformation("The downloaded launcher application update was handed to Velopack.");
                return;
            }

            _logger.LogWarning(
                "The Velopack application-update handoff failed; falling back to a normal launcher restart.");
        }
        else if (restartKind == LauncherRestartKind.Administrator)
        {
            LauncherRestartResult administratorResult =
                _hostEnvironmentService.TryRestartCurrentProcess(asAdministrator: true);
            if (administratorResult.Succeeded)
            {
                return;
            }

            _logger.LogWarning(
                "The launcher could not restart as administrator; falling back to a normal launcher restart. {RestartError}",
                administratorResult.ErrorMessage);
        }

        LauncherRestartResult result = _hostEnvironmentService.TryRestartCurrentProcess(asAdministrator: false);
        if (!result.Succeeded)
        {
            _logger.LogError(
                "The requested launcher restart could not start a replacement process. {RestartError}",
                result.ErrorMessage);
        }
    }

    private void Cleanup(LauncherPaths paths)
    {
        try
        {
            if (!_launchPreparationService.Cleanup(paths, CancellationToken.None))
            {
                _logger.LogWarning("Deployment cleanup did not complete successfully on shutdown.");
            }
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Could not return the game folder to its original state on shutdown.");
        }
    }
}
