using System;
using System.Threading.Tasks;
using GenLauncherGO.Features.Updating.AppUpdate;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

/// <summary>
///     Builds the real application-update service with only the external updater replaced.
/// </summary>
internal static class TestLauncherApplicationUpdateService
{
    public static VelopackLauncherApplicationUpdateService Create(
        string? downloadedVersion = null,
        Func<bool>? tryHandoffToUpdateAndRestart = null)
    {
        return new VelopackLauncherApplicationUpdateService(
            true,
            _ => Task.FromResult(downloadedVersion),
            tryHandoffToUpdateAndRestart ?? (() => false),
            NullLogger<VelopackLauncherApplicationUpdateService>.Instance);
    }
}
