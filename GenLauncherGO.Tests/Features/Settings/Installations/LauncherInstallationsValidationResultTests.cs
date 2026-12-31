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
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Create_WithOneValidPath_ReturnsCanonicalSet()
    {
        const string CanonicalPath = @"C:\Games\Generals";

        var result = LauncherInstallationsValidationResult.Create(
            new LauncherInstallations { Generals = @"C:\Games\GENERALS" },
            GameInstallationValidationResult.Valid(CanonicalPath),
            GameInstallationValidationResult.Invalid(GameInstallationValidationFailure.PathMissing));

        result.IsValid.Should().BeTrue();
        result.HasOverlappingPaths.Should().BeFalse();
        result.CanonicalInstallations.Should().Be(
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

        result.IsValid.Should().BeFalse();
        result.CanonicalInstallations.Should().Be(
            new LauncherInstallations { Generals = @"C:\Games\Generals" });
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

        result.IsValid.Should().BeFalse();
        result.HasOverlappingPaths.Should().BeTrue();
    }
}
