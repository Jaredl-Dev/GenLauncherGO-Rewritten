using GenLauncherGO.Features.Launcher;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Shared.Dialogs;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

internal static class TestLauncherCloseCoordinator
{
    public static LauncherCloseCoordinator Create(
        LauncherPackageActivityService packageActivityService,
        ILauncherDialogService? dialogService = null,
        LauncherLaunchCoordinator? launchCoordinator = null)
    {
        ILauncherDialogService resolvedDialogService = dialogService ?? Substitute.For<ILauncherDialogService>();
        return new LauncherCloseCoordinator(
            launchCoordinator ?? TestLauncherLaunchCoordinator.Create(
                packageActivityService,
                dialogService: resolvedDialogService),
            packageActivityService,
            resolvedDialogService,
            new FakeStringLocalizer(),
            NullLogger<LauncherCloseCoordinator>.Instance);
    }
}
