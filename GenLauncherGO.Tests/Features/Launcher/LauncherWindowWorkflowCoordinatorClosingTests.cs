using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GenLauncherGO.Features.Launcher;
using GenLauncherGO.Features.Launcher.Views;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Features.Settings;
using GenLauncherGO.Shared.Dialogs;

namespace GenLauncherGO.Tests.Features.Launcher;

public sealed partial class LauncherWindowWorkflowCoordinatorTests
{
    [Fact]
    public void CanCloseAsync_WhilePackageActivityIsActive_AsksForConfirmation()
    {
        StaTestRunner.Run(async () =>
        {
            LauncherPackageActivityService packageActivityService = new();
            packageActivityService.TryBegin(
                    "Shockwave",
                    out LauncherPackageActivityService.LauncherPackageActivityLease? lease)
                .Should()
                .BeTrue();
            ILauncherDialogService dialogService = StubLauncherDialogService.AnsweringWarningConfirmations(false);
            LauncherCloseCoordinator coordinator = TestLauncherCloseCoordinator.Create(
                packageActivityService,
                dialogService);
            var owner = new Window();

            try
            {
                bool canClose = await coordinator.CanCloseAsync(owner, LauncherCloseReason.Exit);

                canClose.Should().BeFalse();
                await dialogService.Received(1).ShowWarningConfirmationAsync(
                    Arg.Any<LauncherInfoDialogRequest>(),
                    Arg.Any<string?>(),
                    owner);
            }
            finally
            {
                lease?.Dispose();
            }
        });
    }

    [Fact]
    public void MainWindowClosing_WhenCloseIsDeclined_LeavesWindowOpenAndEnabled()
    {
        StaTestRunner.Run(async () =>
        {
            LauncherPackageActivityService packageActivityService = new();
            packageActivityService.TryBegin(
                    "Shockwave",
                    out LauncherPackageActivityService.LauncherPackageActivityLease? lease)
                .Should()
                .BeTrue();
            ILauncherDialogService dialogService = StubLauncherDialogService.AnsweringWarningConfirmations(false);
            ILauncherPreferencesService preferencesService = Substitute.For<ILauncherPreferencesService>();
            preferencesService.Current.Returns(new LauncherPreferences());
            FakeLauncherContentCatalog catalog = CreateCatalog();
            LauncherWindowWorkflowCoordinator coordinator = CreateCoordinator(
                packageActivityService,
                dialogService,
                catalog: catalog,
                preferencesService: preferencesService);
            WorkflowFixture fixture = new(catalog, packageActivityService, preferencesService);
            var boundary = new ControlledUiExceptionBoundary();
            MainWindow window = CreateMainWindow(
                fixture.ViewModel,
                coordinator,
                TestLauncherCloseCoordinator.Create(packageActivityService, dialogService),
                boundary);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();

            try
            {
                window.Show();

                window.Close();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

                window.IsVisible.Should().BeTrue();
                window.IsEnabled.Should().BeTrue();
                closed.Task.IsCompleted.Should().BeFalse();
                boundary.CloseAttemptCount.Should().Be(0);
                catalog.SaveCount.Should().Be(0);
            }
            finally
            {
                lease?.Dispose();
                if (window.IsVisible)
                {
                    window.Close();
                    await closed.Task.WaitAsync(TestTimeouts.Wait);
                }

                fixture.Owner.Close();
            }
        });
    }

    [Fact]
    public void MainWindowClosing_WhenApproved_WaitsForCleanupAndWindowOperationsBeforeSavingAndDisposingOnce()
    {
        StaTestRunner.Run(async () =>
        {
            ILauncherDialogService dialogService = StubLauncherDialogService.AnsweringWarningConfirmations(true);
            ILauncherPreferencesService preferencesService = Substitute.For<ILauncherPreferencesService>();
            preferencesService.Current.Returns(new LauncherPreferences());
            FakeLauncherContentCatalog catalog = CreateCatalog();
            LauncherPackageActivityService packageActivityService = new();
            ControllablePackageDownloadService downloadService = new();
            LauncherWindowWorkflowCoordinator coordinator = CreateCoordinator(
                packageActivityService,
                dialogService,
                catalog: catalog,
                preferencesService: preferencesService,
                launcherSettingsWindowFactory: CreateAutoClosingSettingsWindow);
            LauncherContentActionCoordinator contentActionCoordinator = CreateContentActionCoordinator(
                packageActivityService,
                dialogService,
                catalog: catalog,
                packageDownloadService: downloadService);
            WorkflowFixture fixture = new(catalog, packageActivityService, preferencesService);
            ModificationViewModel modification = CreateTile(
                new LauncherContent(CreateVersion("Shockwave", ContentSourceKind.ManagedSingleFile)),
                packageActivityService);
            fixture.AddTile(modification);
            var boundary = new ControlledUiExceptionBoundary();
            MainWindow window = CreateMainWindow(
                fixture.ViewModel,
                coordinator,
                TestLauncherCloseCoordinator.Create(packageActivityService, dialogService),
                boundary,
                contentActionCoordinator);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();

            try
            {
                window.Show();
                Task download = contentActionCoordinator.UpdateModificationAsync(
                    new LauncherWindowContext(fixture.ViewModel, fixture.Content, window),
                    modification);
                await downloadService.Started.Task.WaitAsync(TestTimeouts.Wait);
                boundary.HoldNextWindowOperation();
                window.FindControl<Button>("OptionsButton")!.RaiseEvent(
                    new RoutedEventArgs(Button.ClickEvent));
                await boundary.WindowOperationStarted.Task.WaitAsync(TestTimeouts.Wait);

                boundary.TrackNextCloseOperation();
                window.Close();
                await boundary.ClosePreparationStarted.Task.WaitAsync(TestTimeouts.Wait);
                await downloadService.CancellationObserved.Task.WaitAsync(TestTimeouts.Wait);

                downloadService.Release();
                await download.WaitAsync(TestTimeouts.Wait);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

                closed.Task.IsCompleted.Should().BeFalse();
                catalog.SaveCount.Should().Be(0);

                boundary.ReleaseWindowOperation();
                await closed.Task.WaitAsync(TestTimeouts.Wait);

                boundary.HeldWindowOperationSucceeded.Should().BeTrue();
                catalog.SaveCount.Should().Be(1);
                preferencesService.Received(1).PreferencesChanged -=
                    Arg.Any<EventHandler<LauncherPreferences>>();
            }
            finally
            {
                downloadService.Release();
                boundary.ReleaseWindowOperation();
                if (window.IsVisible)
                {
                    window.Close();
                }

                fixture.Owner.Close();
            }
        });
    }

    [Fact]
    public void MainWindowClosing_WhenBoundaryFails_RestoresEnabledStateAndAllowsRetry()
    {
        StaTestRunner.Run(async () =>
        {
            ILauncherPreferencesService preferencesService = Substitute.For<ILauncherPreferencesService>();
            preferencesService.Current.Returns(new LauncherPreferences());
            FakeLauncherContentCatalog catalog = CreateCatalog();
            bool failFirstSave = true;
            catalog.SaveHandler = () =>
            {
                if (failFirstSave)
                {
                    failFirstSave = false;
                    throw new InvalidOperationException("save failed");
                }
            };
            LauncherPackageActivityService packageActivityService = new();
            LauncherWindowWorkflowCoordinator coordinator = CreateCoordinator(
                packageActivityService,
                catalog: catalog,
                preferencesService: preferencesService);
            WorkflowFixture fixture = new(catalog, packageActivityService, preferencesService);
            var boundary = new ControlledUiExceptionBoundary();
            MainWindow window = CreateMainWindow(
                fixture.ViewModel,
                coordinator,
                TestLauncherCloseCoordinator.Create(packageActivityService),
                boundary);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();

            try
            {
                window.Show();

                boundary.TrackNextCloseOperation();
                window.Close();
                await boundary.CloseAttemptCompleted.Task.WaitAsync(TestTimeouts.Wait);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

                boundary.CloseAttemptCount.Should().Be(1);
                closed.Task.IsCompleted.Should().BeFalse();
                window.IsVisible.Should().BeTrue();
                window.IsEnabled.Should().BeTrue();
                catalog.SaveCount.Should().Be(1);

                boundary.TrackNextCloseOperation();
                window.Close();
                await closed.Task.WaitAsync(TestTimeouts.Wait);

                boundary.CloseAttemptCount.Should().Be(2);
                catalog.SaveCount.Should().Be(2);
                preferencesService.Received(1).PreferencesChanged -=
                    Arg.Any<EventHandler<LauncherPreferences>>();
            }
            finally
            {
                if (window.IsVisible)
                {
                    window.Close();
                }

                fixture.Owner.Close();
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForceCloseRunningProcessAsync_ActiveProcess_HonorsConfirmation(bool confirmed)
    {
        StaTestRunner.Run(async () =>
        {
            ControllableGameProcessLaunch game = new();
            ILauncherDialogService dialogService = StubLauncherDialogService.AnsweringWarningConfirmations(confirmed);
            LauncherPackageActivityService packageActivityService = new();
            LauncherLaunchCoordinator launchCoordinator = TestLauncherLaunchCoordinator.Create(
                packageActivityService,
                processLauncher: game.Launcher,
                dialogService: dialogService);
            LauncherWindowWorkflowCoordinator coordinator = CreateCoordinator(
                packageActivityService,
                dialogService,
                launchCoordinator: launchCoordinator);
            var owner = new Window();

            game.Start(launchCoordinator, owner);
            try
            {
                await game.WaitUntilRunningAsync();
                await coordinator.ForceCloseRunningProcessAsync(owner);
            }
            finally
            {
                await game.ExitAsync();
            }

            await dialogService.Received(1).ShowWarningConfirmationAsync(
                Arg.Any<LauncherInfoDialogRequest>(),
                Arg.Any<string?>(),
                owner);
            game.Operation.Received(confirmed ? 1 : 0).ForceClose();
        });
    }

    [Fact]
    public void CanCloseAsync_WhileTheGameRuns_RefusesToClose()
    {
        StaTestRunner.Run(async () =>
        {
            ControllableGameProcessLaunch game = new();
            ILauncherDialogService dialogService = Substitute.For<ILauncherDialogService>();
            LauncherPackageActivityService packageActivityService = new();
            LauncherLaunchCoordinator launchCoordinator = TestLauncherLaunchCoordinator.Create(
                packageActivityService,
                processLauncher: game.Launcher,
                dialogService: dialogService);
            LauncherCloseCoordinator coordinator = TestLauncherCloseCoordinator.Create(
                packageActivityService,
                dialogService,
                launchCoordinator);
            var owner = new Window();
            game.Start(launchCoordinator, owner);

            try
            {
                await game.WaitUntilRunningAsync();

                bool canClose = await coordinator.CanCloseAsync(owner, LauncherCloseReason.Exit);

                canClose.Should().BeFalse();
            }
            finally
            {
                await game.ExitAsync();
            }
        });
    }
}
