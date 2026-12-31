using GenLauncherGO.Shared.Runtime;
using GenLauncherGO.Shared.Themes;

namespace GenLauncherGO.Tests.Testing.Builders;

/// <summary>
///     Builds the runtime context on the single launcher layout <see cref="TestLauncherPaths" /> owns.
/// </summary>
internal static class TestLauncherRuntimeContext
{
    internal const string LauncherVersion = "1.0.0-test";

    public static LauncherRuntimeContext Create(
        SupportedGame currentlyManagedGame = SupportedGame.ZeroHour,
        ColorsInfo? colors = null)
    {
        return Create(
            TestLauncherPaths.Create(game: currentlyManagedGame),
            LauncherVersion,
            colors);
    }

    public static LauncherRuntimeContext Create(
        LauncherPaths paths,
        string version = LauncherVersion,
        ColorsInfo? colors = null)
    {
        return new LauncherRuntimeContext(TestLauncherPaths.CreateRuntimePathContext(paths), version)
        {
            Colors = colors ?? TestLauncherTheme.Create()
        };
    }
}
