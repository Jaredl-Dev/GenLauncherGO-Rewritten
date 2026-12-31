using GenLauncherGO.Shared.Persistence;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Mods;

/// <summary>
///     Stores launcher content state in a YAML-backed document.
/// </summary>
internal sealed class YamlLauncherContentStateStore
{
    private readonly AtomicFileWriter _atomicFileWriter;

    private readonly ILogger<YamlDocumentStore<LauncherContentState>> _logger;

    public YamlLauncherContentStateStore(
        AtomicFileWriter atomicFileWriter,
        ILogger<YamlDocumentStore<LauncherContentState>> logger)
    {
        _atomicFileWriter = atomicFileWriter;
        _logger = logger;
    }

    /// <summary>
    ///     Loads persisted launcher content state, returning an empty state when none can be loaded.
    /// </summary>
    public LauncherContentState Load(LauncherPaths paths)
    {
        return CreateDocumentStore(paths).Load(new LauncherContentState());
    }

    public void Save(LauncherPaths paths, LauncherContentState state)
    {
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
