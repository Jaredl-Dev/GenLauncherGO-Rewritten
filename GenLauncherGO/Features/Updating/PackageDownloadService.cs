using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Features.Updating.S3;
using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Remote;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Updating;

/// <summary>
///     Downloads and installs modification packages using the managed package-source policy.
/// </summary>
internal sealed class PackageDownloadService : IPackageDownloadService
{
    private readonly ILogger<PackageDownloadService> _logger;
    private readonly ManagedPackageSourceResolver _packageSourceResolver;
    private readonly LauncherRuntimePathContext _runtimePathContext;
    private readonly S3PackageUpdater _s3PackageUpdater;

    private readonly SingleFilePackageUpdater _singleFilePackageUpdater;

    public PackageDownloadService(
        SingleFilePackageUpdater singleFilePackageUpdater,
        S3PackageUpdater s3PackageUpdater,
        ManagedPackageSourceResolver packageSourceResolver,
        LauncherRuntimePathContext runtimePathContext,
        ILogger<PackageDownloadService> logger)
    {
        _singleFilePackageUpdater = singleFilePackageUpdater;
        _s3PackageUpdater = s3PackageUpdater;
        _packageSourceResolver = packageSourceResolver;
        _runtimePathContext = runtimePathContext;
        _logger = logger;
    }

    public async Task<PackageDownloadResult> DownloadAsync(
        LauncherContent modification,
        LauncherContentVersion version,
        IProgress<PackageUpdateProgress>? progress,
        CancellationToken cancellationToken,
        PackageDownloadPauseController? pauseController = null)
    {
        pauseController ??= new PackageDownloadPauseController();

        IProgress<PackageUpdateProgress>? monotonicProgress = progress is null
            ? null
            : new MonotonicPackageProgress(progress);

        try
        {
            await pauseController.WaitWhilePausedAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            LauncherPaths paths = _runtimePathContext.ActivePaths;
            ManagedPackageSourceResolver.PackageSource? source = await _packageSourceResolver.ResolveAsync(
                version,
                cancellationToken).ConfigureAwait(false);

            switch (source)
            {
                case ManagedPackageSourceResolver.PackageSource.S3 s3Source:
                    await DownloadS3PackageAsync(
                        modification,
                        version,
                        s3Source,
                        paths,
                        monotonicProgress,
                        pauseController,
                        cancellationToken).ConfigureAwait(false);
                    break;

                case ManagedPackageSourceResolver.PackageSource.SingleFile singleFileSource:
                    await DownloadSingleFilePackageAsync(
                        version,
                        singleFileSource.Metadata,
                        paths,
                        monotonicProgress,
                        pauseController,
                        cancellationToken).ConfigureAwait(false);
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Content source '{version.EffectiveContentSourceKind}' is not managed by the package downloader.");
            }

            _logger.LogInformation(
                "Completed package download for {ContentName} {ContentVersion}.",
                version.Name,
                version.Version);
            return PackageDownloadResult.Succeeded();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Canceled package download for {ContentName} {ContentVersion}.",
                version.Name,
                version.Version);
            return PackageDownloadResult.Canceled();
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug(
                exception,
                "Package provider surfaced a failure after cancellation for {ContentName} {ContentVersion}; treating the pre-commit operation as canceled.",
                version.Name,
                version.Version);
            return PackageDownloadResult.Canceled();
        }
        // The host answered but refuses the file: it was deleted, moved or made private, as with the repository's
        // OneDrive links, which are now deleted or behind a sign-in. Unlike a network failure, retrying cannot help.
        catch (Exception exception) when ((FindNetworkFailure(exception) as HttpRequestException)?.StatusCode is
                                              HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or
                                              HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            _logger.LogWarning(
                exception,
                "Download host refused the package for {ContentName} {ContentVersion}.",
                version.Name,
                version.Version);
            return PackageDownloadResult.RecoverableFailure("PackageDownloadFileUnavailable");
        }
        catch (Exception exception) when (FindNetworkFailure(exception) is not null)
        {
            return CreateRecoverableProviderFailure(version, exception);
        }
        catch (InvalidDataException exception)
        {
            _logger.LogWarning(
                exception,
                "Package validation failed for {ContentName} {ContentVersion}.",
                version.Name,
                version.Version);
            return PackageDownloadResult.RecoverableFailure("PackageDownloadValidationFailed");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(
                exception,
                "Package staging or installation failed for {ContentName} {ContentVersion}.",
                version.Name,
                version.Version);
            return PackageDownloadResult.RecoverableFailure("PackageDownloadInstallFailed");
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Package download failed unexpectedly for {ContentName} {ContentVersion}.",
                version.Name,
                version.Version);
            return PackageDownloadResult.UnexpectedFailure();
        }
    }

    private async Task DownloadSingleFilePackageAsync(
        LauncherContentVersion version,
        DownloadFileMetadata metadata,
        LauncherPaths paths,
        IProgress<PackageUpdateProgress>? progress,
        PackageDownloadPauseController pauseController,
        CancellationToken cancellationToken)
    {
        PackageUpdatePathSet packagePaths = CreatePackagePaths(paths, version);
        OwnedDirectoryTree.EnsureExists(
            packagePaths.TemporaryPath.OwnerRoot,
            packagePaths.TemporaryPath.FullPath);

        _logger.LogInformation(
            "Starting single-file package download for {ContentName} {ContentVersion}.",
            version.Name,
            version.Version);

        await _singleFilePackageUpdater.UpdateAsync(
            metadata,
            packagePaths,
            progress,
            cancellationToken,
            pauseController).ConfigureAwait(false);
    }

    private async Task DownloadS3PackageAsync(
        LauncherContent modification,
        LauncherContentVersion version,
        ManagedPackageSourceResolver.PackageSource.S3 source,
        LauncherPaths paths,
        IProgress<PackageUpdateProgress>? progress,
        PackageDownloadPauseController pauseController,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Starting S3 package download for {ContentName} {ContentVersion}.",
            version.Name,
            version.Version);

        await pauseController.WaitWhilePausedAsync(cancellationToken).ConfigureAwait(false);
        LauncherContentVersion? latestInstalledVersion = modification.LatestInstalledVersion;
        PackageUpdatePathSet packagePaths = CreatePackagePaths(
            paths,
            version,
            latestInstalledVersion);

        await _s3PackageUpdater.UpdateAsync(
            new S3PackageUpdateRequest(
                source.Files,
                source.Request,
                packagePaths,
                S3HashValidationPolicy.InstallHashCheckedExtensions),
            progress,
            cancellationToken,
            pauseController).ConfigureAwait(false);
    }

    private static PackageUpdatePathSet CreatePackagePaths(
        LauncherPaths paths,
        LauncherContentVersion version,
        LauncherContentVersion? latestInstalledVersion = null)
    {
        OwnedContentPath installedPath = ResolveVersionPath(paths, version);
        OwnedContentPath? latestInstalledPath = latestInstalledVersion is null
            ? null
            : ResolveVersionPath(paths, latestInstalledVersion);
        return PackageUpdatePathSet.Create(
            paths,
            installedPath,
            latestInstalledPath);
    }

    private static OwnedContentPath ResolveVersionPath(
        LauncherPaths paths,
        LauncherContentVersion version)
    {
        return LauncherContentPathResolver.ResolveVersionPath(
                   paths,
                   version.ContentKey)
               ?? throw new InvalidOperationException(
                   "The package version did not resolve to a supported launcher content path.");
    }

    /// <summary>
    ///     Finds the network failure behind an exception, or returns <see langword="null" /> when there is none.
    /// </summary>
    /// <remarks>
    ///     The downloader reports its last failed attempt inside an <see cref="IOException" />, and a dropped connection is
    ///     an <see cref="IOException" /> itself, so the type alone cannot tell a network failure from a storage failure.
    /// </remarks>
    private static Exception? FindNetworkFailure(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException or HttpIOException or SocketException or TimeoutException)
            {
                return current;
            }
        }

        return null;
    }

    private PackageDownloadResult CreateRecoverableProviderFailure(
        LauncherContentVersion version,
        Exception exception)
    {
        _logger.LogWarning(
            exception,
            "Remote package provider failed for {ContentName} {ContentVersion}.",
            version.Name,
            version.Version);
        return PackageDownloadResult.RecoverableFailure("PackageDownloadProviderFailed");
    }
}
