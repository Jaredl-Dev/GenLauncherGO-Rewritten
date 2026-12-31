using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Features.Updating.S3;
using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Remote;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Features.Updating.S3;

public sealed class S3PackageUpdaterBehaviorTests
{
    [Fact]
    public async Task UpdateAsync_CopiesMatchingFilesFromLatestAndSkipsDownloadAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory), "latest");
        string latestFilePath = Path.Combine(paths.LatestInstalledPath!.FullPath, "Data", "readme.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(latestFilePath)!);
        await File.WriteAllTextAsync(latestFilePath, "payload", TestContext.Current.CancellationToken);

        QueueHttpMessageHandler handler = new();
        S3PackageUpdater updater = CreateUpdater(handler);
        RecordingProgress<PackageUpdateProgress> progress = new();

        await updater.UpdateAsync(
            CreateRequest(
                paths,
                new RemoteFileManifestEntry(
                    "Data/readme.txt",
                    HashOf("payload"),
                    (ulong)new FileInfo(latestFilePath).Length)),
            progress,
            CancellationToken.None);

        handler.Requests.Should().BeEmpty();
        (await File.ReadAllTextAsync(Path.Combine(paths.InstalledPath.FullPath, "Data", "readme.txt"), TestContext.Current.CancellationToken))
            .Should().Be("payload");
        progress.Reports.Should().Contain(report => report.ProgressPercentage == 100);
    }

    [Theory]
    [InlineData("payload", true)]
    [InlineData("stale", false)]
    public async Task UpdateAsync_LatestFileFailingIntegrity_DownloadsReplacementAsync(
        string latestContents,
        bool manifestPublishesHash)
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory), "latest");
        string latestFilePath = Path.Combine(paths.LatestInstalledPath!.FullPath, "Data", "readme.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(latestFilePath)!);
        await File.WriteAllTextAsync(latestFilePath, latestContents, TestContext.Current.CancellationToken);

        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => CreateResponse(CreatePayload(7)));
        S3PackageUpdater updater = CreateUpdater(handler);

        await updater.UpdateAsync(
            CreateRequest(
                paths,
                new RemoteFileManifestEntry(
                    "Data/readme.txt",
                    manifestPublishesHash ? HashOf(CreatePayload(7)) : string.Empty,
                    7)),
            null,
            CancellationToken.None);

        handler.Requests.Should().ContainSingle();
        (await File.ReadAllBytesAsync(Path.Combine(paths.InstalledPath.FullPath, "Data", "readme.txt"), TestContext.Current.CancellationToken))
            .Should().Equal(CreatePayload(7));
    }

    [Fact]
    public async Task UpdateAsync_ReusesInstalledGibVariantForBigManifestEntryAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory), "latest");
        string latestFilePath = Path.Combine(paths.LatestInstalledPath!.FullPath, "Data", "archive.gib");
        Directory.CreateDirectory(Path.GetDirectoryName(latestFilePath)!);
        await File.WriteAllTextAsync(latestFilePath, "payload", TestContext.Current.CancellationToken);

        QueueHttpMessageHandler handler = new();
        S3PackageUpdater updater = CreateUpdater(handler);

        await updater.UpdateAsync(
            CreateRequest(
                paths,
                new RemoteFileManifestEntry(
                    "Data/archive.big",
                    HashOf("payload"),
                    (ulong)new FileInfo(latestFilePath).Length)),
            null,
            CancellationToken.None);

        handler.Requests.Should().BeEmpty();
        (await File.ReadAllTextAsync(Path.Combine(paths.InstalledPath.FullPath, "Data", "archive.gib"), TestContext.Current.CancellationToken))
            .Should().Be("payload");
        File.Exists(Path.Combine(paths.InstalledPath.FullPath, "Data", "archive.big")).Should().BeFalse();
    }

    [Fact]
    public async Task UpdateAsync_RejectsManifestPathOutsideTemporaryFolderAsync()
    {
        using TestDirectory testDirectory = new();
        LauncherPaths launcherPaths = TestLauncherPaths.Create(testDirectory);
        PackageUpdatePathSet paths = CreatePackagePaths(launcherPaths);
        S3PackageUpdater updater = CreateUpdater(new QueueHttpMessageHandler());

        Func<Task> act = async () => await updater.UpdateAsync(
            CreateRequest(
                paths,
                new RemoteFileManifestEntry("../escape.txt", HashOf(CreatePayload(1)), 1)),
            null,
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
        File.Exists(Path.Combine(launcherPaths.PackagesDirectory, "escape.txt")).Should().BeFalse();
    }

    [Fact]
    public async Task UpdateAsync_PrunesStaleTemporaryFilesBeforeInstallingAsync()
    {
        using TestDirectory testDirectory = new();
        LauncherPaths launcherPaths = TestLauncherPaths.Create(testDirectory);
        PackageUpdatePathSet canonicalPaths = CreatePackagePaths(launcherPaths);
        var paths = new PackageUpdatePathSet(
            new OwnedContentPath(
                launcherPaths.PackagesDirectory,
                Path.Combine(launcherPaths.PackagesDirectory, "NProject Mod", "2.11")),
            canonicalPaths.InstalledPath,
            canonicalPaths.BackupPath);
        Directory.CreateDirectory(paths.TemporaryPath.FullPath);
        await File.WriteAllTextAsync(Path.Combine(paths.TemporaryPath.FullPath, "stale.txt"), "stale", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(paths.TemporaryPath.FullPath, "readme.txt"), "payload", TestContext.Current.CancellationToken);

        S3PackageUpdater updater = CreateUpdater(new QueueHttpMessageHandler());

        await updater.UpdateAsync(
            CreateRequest(
                paths,
                new RemoteFileManifestEntry("readme.txt", HashOf("payload"), 7)),
            null,
            CancellationToken.None);

        File.Exists(Path.Combine(paths.InstalledPath.FullPath, "stale.txt")).Should().BeFalse();
        (await File.ReadAllTextAsync(Path.Combine(paths.InstalledPath.FullPath, "readme.txt"), TestContext.Current.CancellationToken))
            .Should().Be("payload");
        Directory.Exists(launcherPaths.PackagesDirectory).Should().BeFalse();
        Directory.Exists(launcherPaths.TempDirectory).Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_RemovesUnsafeStagingLinkWithoutDeletingTargetAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        string outsidePath = testDirectory.CreateDirectory("outside");
        Directory.CreateDirectory(paths.TemporaryPath.FullPath);
        await File.WriteAllTextAsync(Path.Combine(paths.TemporaryPath.FullPath, "readme.txt"), "payload", TestContext.Current.CancellationToken);
        string outsideFile = Path.Combine(outsidePath, "outside.txt");
        await File.WriteAllTextAsync(outsideFile, "outside", TestContext.Current.CancellationToken);
        ReparsePointTestSupport.CreateDirectoryJunction(
            Path.Combine(paths.TemporaryPath.FullPath, "linked"),
            outsidePath);

        S3PackageUpdater updater = CreateUpdater(new QueueHttpMessageHandler());

        await updater.UpdateAsync(
            CreateRequest(
                paths,
                new RemoteFileManifestEntry("readme.txt", HashOf("payload"), 7)),
            null,
            CancellationToken.None);

        Directory.Exists(Path.Combine(paths.InstalledPath.FullPath, "linked")).Should().BeFalse();
        (await File.ReadAllTextAsync(outsideFile, TestContext.Current.CancellationToken)).Should().Be("outside");
    }

    /// <summary>
    ///     Cancellation between the transfer and the install must leave the installed folder untouched and keep the
    ///     staged bytes, so the next attempt resumes instead of fetching the package again.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_CancellationAfterDownload_KeepsStagedFileAndSkipsInstallAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        using CancellationTokenSource cancellation = new();
        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new CancelAtEndStream(CreatePayload(5), cancellation))
        });
        S3PackageUpdater updater = CreateUpdater(handler);

        Func<Task> update = () => updater.UpdateAsync(
            CreateRequest(
                paths,
                new RemoteFileManifestEntry("Data/readme.txt", HashOf(CreatePayload(5)), 5)),
            null,
            cancellation.Token);

        await update.Should().ThrowAsync<OperationCanceledException>();
        Directory.Exists(paths.InstalledPath.FullPath).Should().BeFalse();
        (await File.ReadAllBytesAsync(Path.Combine(paths.TemporaryPath.FullPath, "Data", "readme.txt"), TestContext.Current.CancellationToken))
            .Should().Equal(CreatePayload(5));
    }

    [Theory]
    [InlineData("Data/readme.txt")]
    [InlineData(@"Data\readme.txt")]
    public async Task RepairFilesAsync_DownloadsSelectedModifiedFileInPlaceAsync(string manifestFileName)
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        string staleFilePath = Path.Combine(paths.InstalledPath.FullPath, "Data", "readme.txt");
        string keepFilePath = Path.Combine(paths.InstalledPath.FullPath, "Data", "keep.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(staleFilePath)!);
        await File.WriteAllTextAsync(staleFilePath, "stale", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(keepFilePath, "keep", TestContext.Current.CancellationToken);

        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => CreateResponse(CreatePayload(5)));
        S3PackageUpdater updater = CreateUpdater(handler);
        RecordingProgress<PackageUpdateProgress> progress = new();

        await updater.RepairFilesAsync(
            CreateRepairRequest(
                paths.InstalledPath,
                new RemoteFileManifestEntry(manifestFileName, HashOf(CreatePayload(5)), 5)),
            progress,
            CancellationToken.None);

        HttpRequestMessage request = handler.Requests.Should().ContainSingle().Which;
        request.RequestUri!.AbsolutePath.Should().Be("/mods/folder/Data/readme.txt");
        (await File.ReadAllBytesAsync(staleFilePath, TestContext.Current.CancellationToken)).Should().AllBeEquivalentTo((byte)'x');
        (await File.ReadAllTextAsync(keepFilePath, TestContext.Current.CancellationToken)).Should().Be("keep");
        progress.Reports.Should().ContainSingle(report =>
            report.TotalBytes == 5 &&
            report.BytesRead == 5 &&
            report.ProgressPercentage == 100);
    }

    [Fact]
    public async Task RepairFilesAsync_RejectsLinkedInstalledTreeWithoutMutatingTargetAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        string outsidePath = testDirectory.CreateDirectory("outside");
        string outsideFilePath = Path.Combine(outsidePath, "readme.txt");
        await File.WriteAllTextAsync(outsideFilePath, "outside", TestContext.Current.CancellationToken);
        ReparsePointTestSupport.CreateDirectoryJunction(paths.InstalledPath.FullPath, outsidePath);
        QueueHttpMessageHandler handler = new();
        S3PackageUpdater updater = CreateUpdater(handler);

        Func<Task> repair = () => updater.RepairFilesAsync(
            CreateRepairRequest(
                paths.InstalledPath,
                new RemoteFileManifestEntry("readme.txt", HashOf(CreatePayload(5)), 5)),
            null,
            CancellationToken.None);

        await repair.Should().ThrowAsync<InvalidDataException>()
            .WithMessage("*reparse point*");
        handler.Requests.Should().BeEmpty();
        (await File.ReadAllTextAsync(outsideFilePath, TestContext.Current.CancellationToken)).Should().Be("outside");
    }

    [Fact]
    public async Task RepairFilesAsync_ResumesExistingPartialInstalledFileAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        string destinationPath = Path.Combine(paths.InstalledPath.FullPath, "Data", "readme.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        await File.WriteAllBytesAsync(destinationPath, [1, 2], TestContext.Current.CancellationToken);
        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ =>
        {
            HttpResponseMessage response = new(HttpStatusCode.PartialContent)
            {
                Content = new ByteArrayContent([3, 4, 5])
            };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(2, 4, 5);
            return response;
        });
        S3PackageUpdater updater = CreateUpdater(handler);

        await updater.RepairFilesAsync(
            CreateRepairRequest(
                paths.InstalledPath,
                new RemoteFileManifestEntry("Data/readme.txt", string.Empty, 5)),
            null,
            CancellationToken.None);

        handler.RangeHeaders.Should().Equal("bytes=2-");
        (await File.ReadAllBytesAsync(destinationPath, TestContext.Current.CancellationToken)).Should().Equal([1, 2, 3, 4, 5]);
    }

    [Fact]
    public async Task RepairFilesAsync_ExactSizeHashMismatch_RemovesStaleFileBeforeDownloadAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        string destinationPath = Path.Combine(paths.InstalledPath.FullPath, "Data", "readme.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        await File.WriteAllBytesAsync(destinationPath, [1, 2, 3, 4, 5], TestContext.Current.CancellationToken);
        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => CreateResponse(CreatePayload(5)));
        S3PackageUpdater updater = CreateUpdater(handler);
        RecordingProgress<PackageUpdateProgress> progress = new();

        await updater.RepairFilesAsync(
            CreateRepairRequest(
                paths.InstalledPath,
                new RemoteFileManifestEntry("Data/readme.txt", HashOf(CreatePayload(5)), 5)),
            progress,
            CancellationToken.None);

        // A leftover file of the right size passes for a finished download, so the repair would count it twice.
        progress.Reports.Should().OnlyContain(report => report.TotalBytes == 5);
        handler.Requests.Should().ContainSingle();
        (await File.ReadAllBytesAsync(destinationPath, TestContext.Current.CancellationToken)).Should().Equal(CreatePayload(5));
    }

    [Fact]
    public async Task RepairFilesAsync_CancellationRetainsPartialFileForResumeAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        string destinationPath = Path.Combine(paths.InstalledPath.FullPath, "Data", "readme.txt");
        using CancellationTokenSource cancellation = new();
        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new CancelAtEndStream([1, 2], cancellation))
        });
        S3PackageUpdater updater = CreateUpdater(handler);

        Func<Task> repair = () => updater.RepairFilesAsync(
            CreateRepairRequest(
                paths.InstalledPath,
                new RemoteFileManifestEntry("Data/readme.txt", HashOf(CreatePayload(5)), 5)),
            null,
            cancellation.Token);

        await repair.Should().ThrowAsync<OperationCanceledException>();
        handler.Requests.Should().ContainSingle();
        (await File.ReadAllBytesAsync(destinationPath, TestContext.Current.CancellationToken)).Should().Equal([1, 2]);
    }

    [Fact]
    public async Task RepairFilesAsync_RepeatedHashMismatchFailsAfterThreeAttemptsAsync()
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        QueueHttpMessageHandler handler = new();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            handler.Enqueue(_ => CreateResponse(CreatePayload(5)));
        }

        S3PackageUpdater updater = CreateUpdater(handler);

        Func<Task> repair = () => updater.RepairFilesAsync(
            CreateRepairRequest(
                paths.InstalledPath,
                new RemoteFileManifestEntry("Data/readme.txt", HashOf("other"), 5)),
            null,
            CancellationToken.None);

        await repair.Should().ThrowAsync<IOException>();
        handler.Requests.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("Data/file.big", "data/file.gib")]
    [InlineData("Data/file.txt", @"data\file.txt")]
    public async Task UpdateAsync_RejectsDuplicateNormalizedManifestDestinationsAsync(
        string firstFile,
        string secondFile)
    {
        using TestDirectory testDirectory = new();
        PackageUpdatePathSet paths = CreatePackagePaths(TestLauncherPaths.Create(testDirectory));
        S3PackageUpdater updater = CreateUpdater(new QueueHttpMessageHandler());
        S3PackageUpdateRequest request = CreateRequest(
            paths,
            new RemoteFileManifestEntry(firstFile, string.Empty, 1),
            new RemoteFileManifestEntry(secondFile, string.Empty, 1));

        Func<Task> update = () => updater.UpdateAsync(
            request,
            null,
            CancellationToken.None);

        await update.Should().ThrowAsync<InvalidDataException>()
            .WithMessage("*duplicate local file destinations*");
    }

    private static S3PackageUpdater CreateUpdater(QueueHttpMessageHandler handler)
    {
        return new S3PackageUpdater(
            new ResumableHttpFileDownloader(new HttpClient(handler)),
            new Md5FileHashService(),
            NullLogger<S3PackageUpdater>.Instance);
    }

    private static PackageUpdatePathSet CreatePackagePaths(
        LauncherPaths launcherPaths,
        string? latestRelativePath = null)
    {
        var installedPath = new OwnedContentPath(
            launcherPaths.ModsDirectory,
            Path.Combine(launcherPaths.ModsDirectory, "installed"));
        OwnedContentPath? latestInstalledPath = latestRelativePath is null
            ? null
            : new OwnedContentPath(
                launcherPaths.ModsDirectory,
                Path.Combine(launcherPaths.ModsDirectory, latestRelativePath));
        return PackageUpdatePathSet.Create(launcherPaths, installedPath, latestInstalledPath);
    }

    private static S3PackageUpdateRequest CreateRequest(
        PackageUpdatePathSet paths,
        params RemoteFileManifestEntry[] files)
    {
        return new S3PackageUpdateRequest(
            files,
            CreateSource(),
            paths,
            CreateHashCheckedExtensions());
    }

    private static S3PackageFileRepairRequest CreateRepairRequest(
        OwnedContentPath installedPath,
        params RemoteFileManifestEntry[] files)
    {
        return new S3PackageFileRepairRequest(
            files,
            CreateSource(),
            installedPath,
            CreateHashCheckedExtensions());
    }

    private static HashSet<string> CreateHashCheckedExtensions()
    {
        return new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".big", ".gib" };
    }

    private static S3ObjectManifestRequest CreateSource()
    {
        return new S3ObjectManifestRequest(
            "https://example.test",
            "mods",
            "folder",
            "access",
            "secret");
    }

    private static string HashOf(string contents)
    {
        return HashOf(Encoding.UTF8.GetBytes(contents));
    }

    private static string HashOf(byte[] contents)
    {
        return Convert.ToHexString(MD5.HashData(contents));
    }

    private static HttpResponseMessage CreateResponse(byte[] payload)
    {
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
    }

    private static byte[] CreatePayload(int length)
    {
        byte[] payload = new byte[length];
        Array.Fill(payload, (byte)'x');
        return payload;
    }
}
