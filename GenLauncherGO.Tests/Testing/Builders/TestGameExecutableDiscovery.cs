using GenLauncherGO.Features.Settings.Executables;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

internal static class TestGameExecutableDiscovery
{
    /// <summary>
    ///     Builds executable discovery that never reads this computer's registry for a GeneralsOnline installation.
    /// </summary>
    public static WindowsGameExecutableDiscoveryService Create(LauncherRuntimePathContext runtimePaths)
    {
        return new WindowsGameExecutableDiscoveryService(
            runtimePaths,
            NullLogger<WindowsGameExecutableDiscoveryService>.Instance,
            () => null);
    }
}
