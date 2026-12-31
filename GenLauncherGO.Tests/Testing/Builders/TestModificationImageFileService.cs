using GenLauncherGO.Features.Mods.Images;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

internal static class TestModificationImageFileService
{
    public static FileSystemModificationImageFileService Create(LauncherRuntimePathContext runtimePaths)
    {
        return new FileSystemModificationImageFileService(
            runtimePaths,
            NullLogger<FileSystemModificationImageFileService>.Instance);
    }
}
