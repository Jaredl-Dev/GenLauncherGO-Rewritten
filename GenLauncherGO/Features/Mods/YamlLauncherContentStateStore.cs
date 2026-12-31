using System;
using GenLauncherGO.Shared.Persistence;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Mods;

/// <summary>
///     Stores launcher content state in a YAML-backed document.
/// </summary>
internal sealed class YamlLauncherContentStateStore
{
    private readonly IAtomicFileWriter _atomicFileWriter;

    private readonly ILogger<YamlDocumentStore<LauncherContentState>> _logger;

    public YamlLauncherContentStateStore(
        IAtomicFileWriter atomicFileWriter,
        ILogger<YamlDocumentStore<LauncherContentState>> logger)
    {
        _atomicFileWriter = atomicFileWriter ?? throw new ArgumentNullException(nameof(atomicFileWriter));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Loads persisted launcher content state, returning an empty state when none can be loaded.
    /// </summary>
    public LauncherContentState Load(LauncherPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        return CreateDocumentStore(paths).Load(new LauncherContentState());
    }

    public void Save(LauncherPaths paths, LauncherContentState state)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(state);

        CreateDocumentStore(paths).Save(state);
    }

    private YamlDocumentStore<LauncherContentState> CreateDocumentStore(LauncherPaths paths)
    {
        return new YamlDocumentStore<LauncherContentState>(
            paths.LauncherDataFilePath,
            _atomicFileWriter,
            _logger);
    }
}
