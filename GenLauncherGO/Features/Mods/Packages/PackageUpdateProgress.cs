using System;

namespace GenLauncherGO.Features.Mods.Packages;

internal sealed record PackageUpdateProgress(
    long? TotalBytes,
    long BytesRead,
    double? ProgressPercentage,
    double? DownloadSpeedBytesPerSecond = null,
    TimeSpan? EstimatedTimeRemaining = null);
