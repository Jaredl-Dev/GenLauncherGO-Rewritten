using System.Net.Http;
using GenLauncherGO.Features.Integrity;
using GenLauncherGO.Features.Integrity.Resolution;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Features.Updating;
using GenLauncherGO.Features.Updating.S3;
using GenLauncherGO.Shared.Archives;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Persistence;
using GenLauncherGO.Shared.Remote;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

/// <summary>
///     Builds the integrity coordinator over real files, with only its network access replaced.
/// </summary>
internal static class TestLaunchContentIntegrityCoordinator
{
    public static LaunchContentIntegrityCoordinator Create(
        LauncherRuntimePathContext? runtimePaths = null,
        LauncherPackageActivityService? packageActivityService = null,
        ILauncherStringLocalizer? stringLocalizer = null)
    {
        return new LaunchContentIntegrityCoordinator(
            CreateResolutionService(),
            runtimePaths ?? TestLauncherPaths.CreateRuntimePathContext(TestLauncherPaths.Create()),
            packageActivityService ?? new LauncherPackageActivityService(),
            stringLocalizer ?? new FakeStringLocalizer(),
            NullLogger<LaunchContentIntegrityCoordinator>.Instance);
    }

    public static FileSystemLaunchContentIntegrityResolutionService CreateResolutionService()
    {
        IResumableFileDownloader fileDownloader = Substitute.For<IResumableFileDownloader>();
        HttpClient httpClient = new(new QueueHttpMessageHandler());
        Md5FileHashService fileHashService = new();
        return new FileSystemLaunchContentIntegrityResolutionService(
            new FileSystemContentIntegrityService(
                new AtomicFileWriter(),
                NullLogger<FileSystemContentIntegrityService>.Instance),
            new ManagedPackageSourceResolver(
                new HttpDownloadFileMetadataReader(httpClient),
                new S3ObjectManifestReader(httpClient, NullLogger<S3ObjectManifestReader>.Instance),
                NullLogger<ManagedPackageSourceResolver>.Instance),
            new S3PackageUpdater(fileDownloader, fileHashService, NullLogger<S3PackageUpdater>.Instance),
            new SingleFilePackageUpdater(
                fileDownloader,
                new ArchiveExtractor(),
                NullLogger<SingleFilePackageUpdater>.Instance),
            fileHashService,
            NullLogger<FileSystemLaunchContentIntegrityResolutionService>.Instance);
    }
}
