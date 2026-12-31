using System.Collections.Generic;
using System.IO;
using GenLauncherGO.Features.Settings.Executables;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Features.Settings.Executables;

public sealed class WindowsGameExecutableDiscoveryServiceTests
{
    [Fact]
    public void GetGameClients_ReturnsGeneralsOnlineThenCommunityThenRetailWithAvailability()
    {
        using var directory = new TestDirectory();
        LauncherPaths paths = TestLauncherPaths.Create(Path.Combine(directory.Path, "Game"));
        CreateGameFile(paths, "generalszh.exe");
        CreateGameFile(paths, "generals.exe");
        string launcherPath = directory.CreateFile(Path.Combine("genonline", "genonline_launcher.exe"));
        WindowsGameExecutableDiscoveryService service = CreateService(paths, Path.GetDirectoryName(launcherPath));

        IReadOnlyList<BuiltInExecutable> clients = service.GetGameClients();

        clients.Should().HaveCount(3);
        clients[0].ExecutablePath.Should().Be(launcherPath);
        clients[0].Kind.Should().Be(BuiltInExecutableKind.GeneralsOnline);
        clients[0].IsAvailable.Should().BeTrue();
        clients[1].ExecutablePath.Should().Be("generalszh.exe");
        clients[1].Kind.Should().Be(BuiltInExecutableKind.Community);
        clients[1].IsAvailable.Should().BeTrue();
        clients[2].ExecutablePath.Should().Be("generals.exe");
        clients[2].Kind.Should().Be(BuiltInExecutableKind.Retail);
        clients[2].IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void GetWorldBuilders_ReturnsRetailThenCommunityWhenPresent()
    {
        using var directory = new TestDirectory();
        LauncherPaths paths = TestLauncherPaths.Create(Path.Combine(directory.Path, "Game"));
        CreateGameFile(paths, "WorldBuilder.exe");
        CreateGameFile(paths, "worldbuilderzh.exe");
        WindowsGameExecutableDiscoveryService service = CreateService(paths);

        IReadOnlyList<BuiltInExecutable> worldBuilders =
            service.GetWorldBuilders();

        worldBuilders.Should().HaveCount(2);
        worldBuilders[0].ExecutablePath.Should().Be("WorldBuilder.exe");
        worldBuilders[0].Kind.Should().Be(BuiltInExecutableKind.Retail);
        worldBuilders[0].IsAvailable.Should().BeTrue();
        worldBuilders[1].ExecutablePath.Should().Be("worldbuilderzh.exe");
        worldBuilders[1].Kind.Should().Be(BuiltInExecutableKind.Community);
        worldBuilders[1].IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void IsExecutableAvailable_ChecksRelativeNamesInGameDirectory()
    {
        using var directory = new TestDirectory();
        LauncherPaths paths = TestLauncherPaths.Create(Path.Combine(directory.Path, "Game"));
        CreateGameFile(paths, "generalszh.exe");
        WindowsGameExecutableDiscoveryService service = CreateService(paths);

        bool available = service.IsExecutableAvailable("generalszh.exe");
        bool missing = service.IsExecutableAvailable("missing.exe");

        available.Should().BeTrue();
        missing.Should().BeFalse();
    }

    [SymbolicLinkFact]
    public void IsExecutableAvailable_RejectsRootLevelSymbolicLink()
    {
        using var directory = new TestDirectory();
        LauncherPaths paths = TestLauncherPaths.Create(Path.Combine(directory.Path, "Game"));
        Directory.CreateDirectory(paths.GameDirectory);
        string targetPath = directory.CreateFile("target.exe", string.Empty);
        SymbolicLinkTestSupport.CreateFileLink(
            Path.Combine(paths.GameDirectory, "custom.exe"),
            targetPath);
        WindowsGameExecutableDiscoveryService service = CreateService(paths);

        service.IsExecutableAvailable("custom.exe").Should().BeFalse();
    }

    [Fact]
    public void Discovery_UsesNewActiveInstallationWithoutRebuildingService()
    {
        using var directory = new TestDirectory();
        string executableDirectory = directory.CreateDirectory("Launcher");
        var storagePaths = new LauncherStoragePaths(executableDirectory);
        LauncherPaths generalsPaths = storagePaths.CreateGamePaths(
            SupportedGame.Generals,
            directory.CreateDirectory("GeneralsGame"));
        LauncherPaths zeroHourPaths = storagePaths.CreateGamePaths(
            SupportedGame.ZeroHour,
            directory.CreateDirectory("ZeroHourGame"));
        CreateGameFile(generalsPaths, "generalsv.exe");
        CreateGameFile(zeroHourPaths, "generalszh.exe");
        var runtimePaths = new LauncherRuntimePathContext(storagePaths, generalsPaths);
        var service = new WindowsGameExecutableDiscoveryService(
            runtimePaths,
            NullLogger<WindowsGameExecutableDiscoveryService>.Instance,
            () => null);

        AssertUnavailableGeneralsOnlineFollowedBy(service.GetGameClients(), "generalsv.exe");

        runtimePaths.SwitchActive(zeroHourPaths);

        AssertUnavailableGeneralsOnlineFollowedBy(service.GetGameClients(), "generalszh.exe");
    }

    private static void AssertUnavailableGeneralsOnlineFollowedBy(
        IReadOnlyList<BuiltInExecutable> clients,
        string expectedAvailableExecutablePath)
    {
        clients[0]
            .Should().Match<BuiltInExecutable>(client =>
                client.ExecutablePath == "genonline_launcher.exe" &&
                client.Kind == BuiltInExecutableKind.GeneralsOnline &&
                !client.IsAvailable);
        clients[1]
            .Should().Match<BuiltInExecutable>(client =>
                client.ExecutablePath == expectedAvailableExecutablePath && client.IsAvailable);
    }

    private static WindowsGameExecutableDiscoveryService CreateService(
        LauncherPaths paths,
        string? generalsOnlineInstallLocation = null)
    {
        return new WindowsGameExecutableDiscoveryService(
            TestLauncherPaths.CreateRuntimePathContext(paths),
            NullLogger<WindowsGameExecutableDiscoveryService>.Instance,
            () => generalsOnlineInstallLocation);
    }

    private static void CreateGameFile(LauncherPaths paths, string fileName)
    {
        Directory.CreateDirectory(paths.GameDirectory);
        File.WriteAllText(Path.Combine(paths.GameDirectory, fileName), string.Empty);
    }

}
