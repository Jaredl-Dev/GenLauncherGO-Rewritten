
namespace GenLauncherGO.Shared.Dialogs;

internal sealed class ManualModificationDialogResult(
    string modificationName,
    string version)
{
    public string ModificationName { get; } = modificationName;

    public string Version { get; } = version;
}
