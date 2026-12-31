using GenLauncherGO.Features.Launcher;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Shared.Dialogs;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

internal static class TestLauncherApplicationUpdateCoordinator
{
    public static LauncherApplicationUpdateCoordinator Create(
        out LauncherCloseCoordinator closeCoordinator,
        LauncherPackageActivityService? packageActivityService = null,
        ILauncherDialogService? dialogService = null,
        LauncherLaunchCoordinator? launchCoordinator = null,
        string? downloadedVersion = "1.2.0")
    {
        LauncherPackageActivityService resolvedPackageActivityService =
            packageActivityService ?? new LauncherPackageActivityService();
        ILauncherDialogService resolvedDialogService =
            dialogService ?? Substitute.For<ILauncherDialogService>();
        FakeStringLocalizer stringLocalizer = new();
        closeCoordinator = TestLauncherCloseCoordinator.Create(
            resolvedPackageActivityService,
            resolvedDialogService,
            launchCoordinator);

        return new LauncherApplicationUpdateCoordinator(
            TestLauncherApplicationUpdateService.Create(downloadedVersion),
            resolvedDialogService,
            closeCoordinator,
            stringLocalizer,
            NullLogger<LauncherApplicationUpdateCoordinator>.Instance,
            _ => true);
    }
}
