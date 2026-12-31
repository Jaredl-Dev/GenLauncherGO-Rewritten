using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using GenLauncherGO.Features.Settings;
using GenLauncherGO.Features.Settings.Installations;
using GenLauncherGO.Features.Settings.Views;
using GenLauncherGO.Features.Startup;
using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Runtime;
using GenLauncherGO.Shared.Themes;

namespace GenLauncherGO.Tests.Features.Startup;

[Collection("Avalonia")]
public sealed class AvaloniaStandaloneStartupWorkflowTests
{
    [Theory]
    [InlineData(SupportedGame.Generals, SupportedGame.ZeroHour)]
    [InlineData(SupportedGame.ZeroHour, SupportedGame.Generals)]
    public async Task RunAsync_OneValidInstallation_UsesCanonicalPathAndPersistsFallbackSelectionAsync(
        object availableGameValue,
        object unavailablePreferenceValue)
    {
        var availableGame = (SupportedGame)availableGameValue;
        var unavailablePreference = (SupportedGame)unavailablePreferenceValue;
        using TestDirectory directory = new();
        var storagePaths = new LauncherStoragePaths(directory.CreateDirectory("Launcher"));
        string gameDirectory = TestGameInstallations.CreateGameDirectory(directory, "Game", availableGame);
        var preferencesService = new RecordingLauncherPreferencesService(new LauncherPreferences
        {
            Installations = new LauncherInstallations().WithPath(availableGame, gameDirectory.ToUpperInvariant()),
            LastSelectedGame = unavailablePreference
        });
        AvaloniaStandaloneStartupWorkflow workflow = CreateWorkflow();

        StandaloneStartupResult result = await workflow.RunAsync(storagePaths, preferencesService);

        result.CanStart.Should().BeTrue();
        result.Game.Should().Be(availableGame);
        result.GameDirectory.Should().Be(PhysicalDirectoryPath.ResolveExisting(gameDirectory));
        preferencesService.Updates.Should().ContainSingle()
            .Which.LastSelectedGame.Should().Be(availableGame);
    }

    [Fact]
    public void RunAsync_OverlappingSavedFolders_RequiresCorrectionAndPreservesSelections()
    {
        StaTestRunner.Run(async () =>
        {
            using TestDirectory directory = new();
            var savedInstallations = new LauncherInstallations
            {
                Generals = TestGameInstallations.CreateGameDirectory(directory, "Game", SupportedGame.Generals),
                ZeroHour = TestGameInstallations.CreateGameDirectory(directory, @"Game\Zero Hour", SupportedGame.ZeroHour)
            };
            var preferencesService = new RecordingLauncherPreferencesService(new LauncherPreferences
            {
                Installations = savedInstallations,
                LastSelectedGame = SupportedGame.Generals
            });
            AvaloniaStandaloneStartupWorkflow workflow = CreateWorkflow();
            using var themeScope = new ApplicationThemeScope();
            LauncherSetupViewModel? setup = null;
            using IDisposable subscription = Window.WindowOpenedEvent.AddClassHandler<LauncherSetupWindow>((window, _) =>
            {
                setup = (LauncherSetupViewModel)window.DataContext!;
                Dispatcher.UIThread.Post(window.Close);
            });

            StandaloneStartupResult result = await workflow.RunAsync(
                new LauncherStoragePaths(directory.CreateDirectory("Launcher")),
                preferencesService);

            result.CanStart.Should().BeFalse();
            setup.Should().NotBeNull();
            setup!.ContinueCommand.CanExecute(null).Should().BeFalse();
            preferencesService.Current.Installations.Should().Be(savedInstallations);
            preferencesService.Updates.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RunAsync_FallbackSelectionCannotBePersisted_ShowsSettingsFailureAndCancelsAsync()
    {
        using TestDirectory directory = new();
        var storagePaths = new LauncherStoragePaths(directory.CreateDirectory("Launcher"));
        var preferencesService = new RecordingLauncherPreferencesService(new LauncherPreferences
        {
            Installations = new LauncherInstallations
            {
                Generals = TestGameInstallations.CreateGameDirectory(directory, "Game", SupportedGame.Generals)
            },
            LastSelectedGame = SupportedGame.ZeroHour
        })
        {
            UpdateFailure = new LauncherPreferencesPersistenceException(new IOException("Disk unavailable."))
        };
        var startupDialogService = new RecordingStartupDialogService();
        AvaloniaStandaloneStartupWorkflow workflow = CreateWorkflow(startupDialogService);

        StandaloneStartupResult result = await workflow.RunAsync(storagePaths, preferencesService);

        result.CanStart.Should().BeFalse();
        preferencesService.Updates.Should().BeEmpty();
        startupDialogService.TitledMessages.Should().ContainSingle();
    }

    [Fact]
    public void ShowBlockingLauncherLocationAsync_LauncherInsideAGame_TellsTheUserToMoveIt()
    {
        StaTestRunner.Run(async () =>
        {
            using TestDirectory directory = new();
            TestGameInstallations.CreateGameDirectory(directory, "Game", SupportedGame.Generals);
            var storagePaths = new LauncherStoragePaths(directory.CreateDirectory(@"Game\Launcher"));
            var startupDialogService = new RecordingStartupDialogService();
            var stringLocalizer = new FakeStringLocalizer();
            AvaloniaStandaloneStartupWorkflow workflow = CreateWorkflow(startupDialogService);
            using ApplicationThemeScope themeScope = new();

            bool blocked = await workflow.ShowBlockingLauncherLocationAsync(storagePaths);

            blocked.Should().BeTrue();
            startupDialogService.TitledMessages.Should().Equal((
                stringLocalizer["StandaloneLocationRequired"],
                stringLocalizer["StandaloneLocationBlockingDescription"]));
            ((ISolidColorBrush)Application.Current!.Resources["GenLauncherBorderColor"]!).Color.Should()
                .Be(LauncherThemePresets.Create(SupportedGame.Generals).GenLauncherBorderColor.Color);
        });
    }

    private static AvaloniaStandaloneStartupWorkflow CreateWorkflow(
        RecordingStartupDialogService? startupDialogService = null)
    {
        return new AvaloniaStandaloneStartupWorkflow(
            TestGameInstallations.CreateService(),
            new StubLauncherFilePicker(),
            new FakeStringLocalizer(),
            startupDialogService ?? new RecordingStartupDialogService());
    }
}
