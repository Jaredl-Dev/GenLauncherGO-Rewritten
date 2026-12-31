
namespace GenLauncherGO.Features.Launcher;

/// <summary>
///     Identifies which replacement path the shutdown sequence must start.
/// </summary>
internal enum LauncherRestartKind
{
    None,
    Normal,
    ApplicationUpdate,
    Administrator
}
