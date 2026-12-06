using System;
using System.IO;
using GenLauncherGO.Features.Startup;

namespace GenLauncherGO.Features.Launching;

/// <summary>
///     Describes one built-in game or World Builder executable: a file name in the active game directory, or the full
///     path of the GeneralsOnline launcher.
/// </summary>
internal sealed class BuiltInExecutable
{
    public BuiltInExecutable(string executablePath, bool isAvailable)
    {
        ExecutablePath = LauncherFileSystemLayout.NormalizeExecutablePath(executablePath);
        Kind = ResolveKind(Path.GetFileName(ExecutablePath));
        IsAvailable = isAvailable;
    }

    public string ExecutablePath { get; }

    public BuiltInExecutableKind Kind { get; }

    public bool IsAvailable { get; }

    private static BuiltInExecutableKind ResolveKind(string executableName)
    {
        if (string.Equals(
                executableName,
                LauncherFileSystemLayout.GeneralsOnlineLauncherFileName,
                StringComparison.OrdinalIgnoreCase))
        {
            return BuiltInExecutableKind.GeneralsOnline;
        }

        return string.Equals(
                   executableName,
                   LauncherFileSystemLayout.RetailGameExecutableFileName,
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   executableName,
                   LauncherFileSystemLayout.RetailWorldBuilderExecutableFileName,
                   StringComparison.OrdinalIgnoreCase)
            ? BuiltInExecutableKind.Retail
            : BuiltInExecutableKind.Community;
    }
}
