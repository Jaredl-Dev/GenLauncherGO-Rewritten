using GenLauncherGO.Features.Startup;

namespace GenLauncherGO.Tests.Features.Startup;

public sealed class WindowsLauncherHostEnvironmentServiceTests
{
    [Fact]
    public void SelectLauncherRootDirectoryForPackagedBuild_ReturnsDurableVelopackRoot()
    {
        const string ProcessPath = @"C:\Portable\current\GenLauncherGO.exe";
        const string PortableRoot = @"C:\Portable";

        string rootDirectory =
            WindowsLauncherHostEnvironmentService.SelectLauncherRootDirectory(PortableRoot, ProcessPath);

        rootDirectory.Should().Be(PortableRoot);
    }

    [Fact]
    public void SelectLauncherRootDirectoryForUnpackagedBuild_ReturnsProcessDirectory()
    {
        const string ProcessPath = @"C:\Development\GenLauncherGO\GenLauncherGO.exe";

        string rootDirectory =
            WindowsLauncherHostEnvironmentService.SelectLauncherRootDirectory(null, ProcessPath);

        rootDirectory.Should().Be(@"C:\Development\GenLauncherGO");
    }
}
