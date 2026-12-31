using System;
using GenLauncherGO.Features.Mods.Packages;

namespace GenLauncherGO.Features.Integrity.Resolution;

/// <summary>
///     Reports package progress for one launch-integrity resolution target.
/// </summary>
internal sealed record LaunchContentIntegrityResolutionProgress
{
    public LaunchContentIntegrityResolutionProgress(
        string targetId,
        PackageUpdateProgress packageProgress)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetId);
        ArgumentNullException.ThrowIfNull(packageProgress);

        TargetId = targetId;
        PackageProgress = packageProgress;
    }

    public string TargetId { get; }

    public PackageUpdateProgress PackageProgress { get; }
}
