using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace GenLauncherGO.Features.Updating.AppUpdate;

/// <summary>
///     Owns portable-only Velopack update checks, downloads, and updater handoff.
/// </summary>
internal sealed class VelopackLauncherApplicationUpdateService
{
    private readonly Func<CancellationToken, Task<string?>> _checkAndDownloadUpdateAsync;
    private readonly Func<string?> _getPendingUpdateVersion;

    private readonly ILogger<VelopackLauncherApplicationUpdateService> _logger;
    private readonly bool _updatesEnabled;
    private readonly Func<bool> _tryHandoffToUpdateAndRestart;

    public VelopackLauncherApplicationUpdateService(
        string repositoryUrl,
        ILogger<VelopackLauncherApplicationUpdateService> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryUrl);

        _logger = logger;

        UpdateInfo? downloadedUpdate = null;
        UpdateManager updateManager = new(new GithubSource(repositoryUrl, null, false));
        _updatesEnabled = updateManager.IsInstalled && updateManager.IsPortable;
        _getPendingUpdateVersion = () => updateManager.UpdatePendingRestart?.Version.ToString();
        _checkAndDownloadUpdateAsync = async cancellationToken =>
        {
            UpdateInfo? update = await updateManager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update == null)
            {
                return null;
            }

            await updateManager.DownloadUpdatesAsync(update, cancelToken: cancellationToken).ConfigureAwait(false);
            downloadedUpdate = update;
            return update.TargetFullRelease.Version.ToString();
        };
        _tryHandoffToUpdateAndRestart = () =>
        {
            VelopackAsset? target = downloadedUpdate?.TargetFullRelease ?? updateManager.UpdatePendingRestart;
            if (target == null)
            {
                return false;
            }

            updateManager.WaitExitThenApplyUpdates(target, silent: true, restart: true);
            return true;
        };
    }

    internal VelopackLauncherApplicationUpdateService(
        bool updatesEnabled,
        Func<CancellationToken, Task<string?>> checkAndDownloadUpdateAsync,
        Func<bool> tryHandoffToUpdateAndRestart,
        ILogger<VelopackLauncherApplicationUpdateService> logger,
        Func<string?>? getPendingUpdateVersion = null)
    {
        _logger = logger;
        _updatesEnabled = updatesEnabled;
        _checkAndDownloadUpdateAsync = checkAndDownloadUpdateAsync;
        _tryHandoffToUpdateAndRestart = tryHandoffToUpdateAndRestart;
        _getPendingUpdateVersion = getPendingUpdateVersion ?? (static () => null);
    }

    /// <summary>
    ///     Surfaces an already-downloaded update, or checks for and downloads one.
    /// </summary>
    /// <returns>The downloaded version string, or <see langword="null" /> when no prompt is needed.</returns>
    public async Task<string?> CheckAndDownloadUpdateAsync(CancellationToken cancellationToken)
    {
        if (!_updatesEnabled)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        string? pendingVersion = TryGetPendingUpdateVersion();
        if (pendingVersion != null)
        {
            return pendingVersion;
        }

        try
        {
            return await _checkAndDownloadUpdateAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "The automatic launcher application-update check or download failed.");
            return null;
        }
    }

    private string? TryGetPendingUpdateVersion()
    {
        try
        {
            return _getPendingUpdateVersion();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "The downloaded application-update state could not be read.");
            return null;
        }
    }

    /// <summary>
    ///     Starts the updater after application cleanup and asks it to wait for this process to exit before applying.
    /// </summary>
    /// <returns><see langword="true" /> when the updater handoff started successfully.</returns>
    public bool TryHandoffToUpdateAndRestart()
    {
        if (!_updatesEnabled)
        {
            return false;
        }

        try
        {
            return _tryHandoffToUpdateAndRestart();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not start the Velopack application-update handoff.");
            return false;
        }
    }
}
