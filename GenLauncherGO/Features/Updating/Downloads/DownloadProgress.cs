namespace GenLauncherGO.Features.Updating.Downloads;

internal sealed record DownloadProgress(
    long? TotalBytes,
    long BytesDownloaded,
    double? ProgressPercentage);
