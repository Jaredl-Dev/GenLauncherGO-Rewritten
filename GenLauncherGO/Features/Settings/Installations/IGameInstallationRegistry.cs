using System.Collections.Generic;
using GenLauncherGO.Shared.Runtime;

namespace GenLauncherGO.Features.Settings.Installations;

/// <summary>
///     Supplies untrusted Windows registry candidates in installation-source priority order.
/// </summary>
internal interface IGameInstallationRegistry
{
    IReadOnlyList<string> ReadCandidates(SupportedGame game);
}
