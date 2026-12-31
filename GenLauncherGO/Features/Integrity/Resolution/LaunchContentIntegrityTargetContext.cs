using GenLauncherGO.Features.Mods;

namespace GenLauncherGO.Features.Integrity.Resolution;

internal sealed record LaunchContentIntegrityTargetContext
{
    public LaunchContentIntegrityTargetContext(
        ContentIntegrityTarget target,
        LauncherContentVersion version)
    {
        Target = target;
        Version = version;
    }

    public ContentIntegrityTarget Target { get; }

    public LauncherContentVersion Version { get; }
}
