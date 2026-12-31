using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Images;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Runtime;
using GenLauncherGO.Shared.Themes;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

/// <summary>
///     Owns the collaborators a modification tile needs but no test is asserting about.
/// </summary>
internal static class TestModificationTile
{
    public static ModificationViewModel Create(
        LauncherContent content,
        ILauncherStringLocalizer? localizer = null,
        LauncherPackageActivityService? activity = null,
        ColorsInfo? colors = null,
        LauncherRuntimeContext? runtimeContext = null)
    {
        LauncherRuntimeContext resolvedRuntimeContext =
            runtimeContext ?? TestLauncherRuntimeContext.Create(colors: colors);
        return new ModificationViewModel(
            content,
            new ModificationImageSourceFactory(NullLogger<ModificationImageSourceFactory>.Instance),
            resolvedRuntimeContext,
            TestModificationImageFileService.Create(resolvedRuntimeContext.RuntimePaths),
            localizer ?? new FakeStringLocalizer(),
            activity ?? new LauncherPackageActivityService(),
            NullLogger<ModificationViewModel>.Instance);
    }
}
