using GenLauncherGO.Features.Settings;
using GenLauncherGO.Features.Settings.Installations;

namespace GenLauncherGO.Tests.Features.Settings.Installations;

public sealed class LauncherInstallationsValidationResultTests
{
    [Fact]
    public void Create_ReportsIdenticalEnteredPathsBeforeFilesystemFailures()
    {
        var notFound = GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.DirectoryNotFound);

        var result = LauncherInstallationsValidationResult.Create(
            new LauncherInstallations
            {
                Generals = @"C:\Missing\Game",
                ZeroHour = @" c:\missing\game "
            },
            notFound,
            notFound);

        result.HasOverlappingPaths.Should().BeTrue();
        result.ValidInstallations.Should().BeNull();
    }

    [Fact]
    public void Create_WithOneValidPath_ReturnsCanonicalSet()
    {
        const string CanonicalPath = @"C:\Games\Generals";

        var result = LauncherInstallationsValidationResult.Create(
            new LauncherInstallations { Generals = @"C:\Games\GENERALS" },
            GameInstallationValidationResult.Valid(CanonicalPath),
            GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathMissing));

        result.HasOverlappingPaths.Should().BeFalse();
        result.ValidInstallations.Should().Be(
            new LauncherInstallations { Generals = CanonicalPath });
    }

    [Fact]
    public void Create_WithInvalidNonemptyPath_RejectsSet()
    {
        var result = LauncherInstallationsValidationResult.Create(
            new LauncherInstallations
            {
                Generals = @"C:\Games\Generals",
                ZeroHour = @"C:\Not-Zero-Hour"
            },
            GameInstallationValidationResult.Valid(@"C:\Games\Generals"),
            GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.DirectoryNotFound));

        result.ValidInstallations.Should().BeNull();
    }

    [Theory]
    [InlineData(@"C:\Games\Shared", @"c:\games\shared")]
    [InlineData(@"C:\Games\Shared", @"C:\Games\Shared\Child")]
    [InlineData(@"C:\Games\Shared\Child", @"C:\Games\Shared")]
    public void Create_WithOverlappingCanonicalPaths_RejectsSet(string generals, string zeroHour)
    {
        var result = LauncherInstallationsValidationResult.Create(
            new LauncherInstallations
            {
                Generals = @"C:\Games\GeneralsAlias",
                ZeroHour = @"C:\Games\ZeroHourAlias"
            },
            GameInstallationValidationResult.Valid(generals),
            GameInstallationValidationResult.Valid(zeroHour));

        result.ValidInstallations.Should().BeNull();
        result.HasOverlappingPaths.Should().BeTrue();
    }
}
