using System.IO;
using System.Threading;
using GenLauncherGO.Features.Launcher;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Settings.Executables;
using GenLauncherGO.Shared.Dialogs;

namespace GenLauncherGO.Tests.Features.Launcher;

public sealed partial class LauncherWindowWorkflowCoordinatorTests
{
    [Fact]
    public void LaunchAsyncWhenExecutable_IsUnavailableShowsErrorAndDoesNotLaunch()
    {
        StaTestRunner.Run(async () =>
        {
            using TestDirectory directory = new();
            ILauncherDialogService dialogService = Substitute.For<ILauncherDialogService>();
            IGameProcessLauncher processLauncher = Substitute.For<IGameProcessLauncher>();
            LauncherWindowWorkflowCoordinator coordinator = CreateCoordinator(
                dialogService: dialogService,
                executablePaths: TestLauncherPaths.Create(directory),
                gameProcessLauncher: processLauncher);
            WorkflowFixture fixture = new(preferencesService: TestPreferencesService.Load(directory));
            fixture.ViewModel.SelectedGameClientOption = new ExecutableOption(
                "Generals",
                "generals.exe",
                false,
                true);

            await coordinator.LaunchAsync(
                GameLaunchTargetKind.GameClient,
                fixture.Context,
                CancellationToken.None);

            await dialogService.Received(1).ShowErrorAsync(
                Arg.Any<LauncherInfoDialogRequest>(),
                fixture.Owner);
            await processLauncher.DidNotReceive().StartAsync(
                Arg.Any<GameLaunchRequest>(),
                Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public void LaunchAsyncForGameWhenProcessSucceeds_EnablesSelectedModificationSupport()
    {
        StaTestRunner.Run(async () =>
        {
            using TestDirectory directory = new();
            directory.CreateFile(Path.Combine("Game", "generals.exe"));
            LauncherContentVersion selectedVersion = CreateVersion("Shockwave", ContentSourceKind.Manual);
            FakeLauncherContentCatalog catalog = CreateCatalog();
            catalog.Data.AddOrUpdate(selectedVersion);
            LauncherWindowWorkflowCoordinator coordinator = CreateCoordinator(
                catalog: catalog,
                executablePaths: TestLauncherPaths.Create(directory));
            WorkflowFixture fixture = new(catalog, preferencesService: TestPreferencesService.Load(directory));
            ModificationViewModel selectedTile = CreateTile(catalog.Data.GetSelectedMod()!);
            fixture.AddTile(selectedTile);
            selectedTile.IsSelected = true;
            fixture.ViewModel.SelectedGameClientOption = new ExecutableOption(
                "Generals",
                "generals.exe",
                true,
                true);

            await coordinator.LaunchAsync(
                GameLaunchTargetKind.GameClient,
                fixture.Context,
                CancellationToken.None);

            selectedTile.SupportButtonBlinking.Should().BeTrue();
        });
    }
}
