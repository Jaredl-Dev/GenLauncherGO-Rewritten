
namespace GenLauncherGO.Shared.Remote;

internal sealed record DownloadProgress(
    long? TotalBytes,
    long BytesDownloaded);
