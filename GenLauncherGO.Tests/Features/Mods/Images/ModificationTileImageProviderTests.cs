using System.IO;
using Avalonia.Media;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Images;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Features.Mods.Images;

public sealed class ModificationTileImageProviderTests
{
    [Fact]
    public void LoadGrayscaleImage_AdvertisingFolderContainsLink_ReturnsNoImage()
    {
        using TestDirectory directory = new();
        LauncherPaths paths = TestLauncherPaths.Create(directory);
        LauncherContentVersion version = TestLauncherContent.Version("Advert", type: ModificationType.Advertising);
        ReparsePointTestSupport.CreateDirectoryJunction(
            Path.Combine(paths.GetModificationImagesDirectory("Advert"), "Linked"),
            directory.CreateDirectory("Outside"));
        ModificationTileImageProvider provider = new(
            new ModificationImageSourceFactory(NullLogger<ModificationImageSourceFactory>.Instance),
            TestLauncherRuntimeContext.Create(paths),
            new FileSystemModificationImageFileService(
                TestLauncherPaths.CreateRuntimePathContext(paths),
                NullLogger<FileSystemModificationImageFileService>.Instance),
            NullLogger.Instance);

        // The main window builds this tile in its constructor, so an exception here stops the launcher from opening.
        IImage? image = provider.LoadGrayscaleImage(new LauncherContent(version), version, false);

        image.Should().BeNull();
    }
}
