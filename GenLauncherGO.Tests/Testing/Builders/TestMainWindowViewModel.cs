using GenLauncherGO.Features.Launcher;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Images;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Features.Settings;
using GenLauncherGO.Features.Settings.Executables;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

/// <summary>
///     Owns the eleven collaborators the main window view model takes, so a test names only the ones it asserts on.
/// </summary>
internal static class TestMainWindowViewModel
{
    public static MainWindowViewModel Create(
        ILauncherContentCatalog? catalog = null,
        ILauncherPreferencesService? preferencesService = null,
        LauncherRuntimeContext? runtimeContext = null,
        LauncherPackageActivityService? packageActivityService = null,
        LauncherLaunchCoordinator? launchCoordinator = null,
        ILauncherStringLocalizer? stringLocalizer = null)
    {
        ILauncherContentCatalog resolvedCatalog = catalog ?? new FakeLauncherContentCatalog();
        ILauncherPreferencesService resolvedPreferencesService =
            preferencesService ?? new RecordingLauncherPreferencesService(new LauncherPreferences());
        LauncherRuntimeContext resolvedRuntimeContext = runtimeContext ?? TestLauncherRuntimeContext.Create();
        ILauncherStringLocalizer resolvedStringLocalizer =
            stringLocalizer ?? new FakeStringLocalizer();
        LauncherPackageActivityService resolvedPackageActivityService =
            packageActivityService ?? new LauncherPackageActivityService();

        return new MainWindowViewModel(
            resolvedPreferencesService,
            new LauncherExecutableSelectionService(
                TestGameExecutableDiscovery.Create(resolvedRuntimeContext.RuntimePaths),
                resolvedRuntimeContext,
                resolvedPreferencesService,
                resolvedStringLocalizer),
            resolvedCatalog,
            resolvedRuntimeContext,
            resolvedStringLocalizer,
            new ModificationImageSourceFactory(NullLogger<ModificationImageSourceFactory>.Instance),
            TestModificationImageFileService.Create(resolvedRuntimeContext.RuntimePaths),
            resolvedPackageActivityService,
            NullLogger<ModificationViewModel>.Instance,
            launchCoordinator ?? TestLauncherLaunchCoordinator.Create(
                resolvedPackageActivityService,
                resolvedPreferencesService,
                resolvedStringLocalizer),
            NullLogger<MainWindowViewModel>.Instance);
    }
}
