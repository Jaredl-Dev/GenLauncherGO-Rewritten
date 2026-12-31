using System.IO;
using GenLauncherGO.Shared.Runtime;

namespace GenLauncherGO.Tests.Shared.Runtime;

public sealed class LauncherDirectoriesTests
{
    [Fact]
    public void TryPrepareLauncherDirectories_WhenDataFolderRefusesNewFiles_ReturnsFalse()
    {
        using var directory = new TestDirectory();
        var paths = new LauncherStoragePaths(directory.Path);
        Directory.CreateDirectory(paths.DataDirectory);
        using var denial = new DeniedFileCreationScope(paths.DataDirectory);

        bool prepared = LauncherDirectories.TryPrepareLauncherDirectories(paths);

        prepared.Should().BeFalse();
    }
}
