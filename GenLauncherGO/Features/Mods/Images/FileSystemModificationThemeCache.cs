using System;
using System.IO;
using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Persistence;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Mods.Images;

/// <summary>
///     Caches published modification palettes as YAML beside the artwork they belong to, so a themed launcher survives
///     an offline restart.
/// </summary>
/// <remarks>
///     This is a cache of remote manifest data, never an authority: whenever the catalog reaches the backend the
///     published palette wins, and a missing or unreadable entry simply means the launcher wears the active game's
///     palette instead.
///     Reusing the modification image cache directory is deliberate: that folder already has an ownership boundary,
///     reparse-point defences, and removal when the content card goes away, so the palette inherits all of it instead
///     of needing a second cache location with its own lifetime rules.
/// </remarks>
internal sealed class FileSystemModificationThemeCache
{
    private readonly IAtomicFileWriter _atomicFileWriter;

    private readonly ILogger<YamlDocumentStore<LauncherContentTheme>> _documentLogger;

    private readonly ILogger<FileSystemModificationThemeCache> _logger;
    private readonly LauncherRuntimePathContext _runtimePathContext;

    public FileSystemModificationThemeCache(
        LauncherRuntimePathContext runtimePathContext,
        IAtomicFileWriter atomicFileWriter,
        ILogger<YamlDocumentStore<LauncherContentTheme>> documentLogger,
        ILogger<FileSystemModificationThemeCache> logger)
    {
        _runtimePathContext = runtimePathContext ?? throw new ArgumentNullException(nameof(runtimePathContext));
        _atomicFileWriter = atomicFileWriter ?? throw new ArgumentNullException(nameof(atomicFileWriter));
        _documentLogger = documentLogger ?? throw new ArgumentNullException(nameof(documentLogger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Stores the palette published for one content version, replacing any previously cached entry.
    /// </summary>
    public void Save(LauncherContentKey contentKey, LauncherContentTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        if (!TryResolveDocumentPath(contentKey, out string documentPath))
        {
            return;
        }

        try
        {
            OwnedDirectoryTree.EnsureExists(
                _runtimePathContext.ActivePaths.ImagesDirectory,
                Path.GetDirectoryName(documentPath)!);
            CreateDocumentStore(documentPath).Save(theme);
        }
        catch (Exception exception) when (ModificationCacheFailure.IsRecoverable(exception))
        {
            // A palette that cannot be cached only costs the offline re-skin, so never fail the catalog for it.
            _logger.LogWarning(
                exception,
                "Could not cache the published palette for {ModificationName} {Version}.",
                contentKey.Name,
                contentKey.Version);
        }
    }

    /// <summary>
    ///     Loads the palette cached for one content version, or <see langword="null" /> when none is available.
    /// </summary>
    public LauncherContentTheme? Load(LauncherContentKey contentKey)
    {
        if (!TryResolveDocumentPath(contentKey, out string documentPath))
        {
            return null;
        }

        try
        {
            YamlDocumentStore<LauncherContentTheme> store = CreateDocumentStore(documentPath);
            if (!store.DocumentExists)
            {
                return null;
            }

            LauncherContentTheme empty = new();
            LauncherContentTheme cached = store.Load(empty);
            return ReferenceEquals(cached, empty) ? null : cached;
        }
        catch (Exception exception) when (ModificationCacheFailure.IsRecoverable(exception))
        {
            _logger.LogWarning(
                exception,
                "Could not read the cached palette for {ModificationName} {Version}.",
                contentKey.Name,
                contentKey.Version);
            return null;
        }
    }

    private bool TryResolveDocumentPath(LauncherContentKey contentKey, out string documentPath)
    {
        documentPath = string.Empty;
        if (string.IsNullOrWhiteSpace(contentKey.Name) || string.IsNullOrWhiteSpace(contentKey.Version))
        {
            return false;
        }

        try
        {
            LauncherPaths paths = _runtimePathContext.ActivePaths;
            documentPath = ModificationImageCachePath.ResolveImagePath(
                paths,
                contentKey.ContentType,
                contentKey.Name,
                ModificationImageCachePath.ResolvePaletteBaseName(contentKey.Version) + ".yaml");
            return true;
        }
        catch (Exception exception) when (ModificationCacheFailure.IsRecoverable(exception))
        {
            _logger.LogWarning(
                exception,
                "Could not resolve the palette cache path for {ModificationName} {Version}.",
                contentKey.Name,
                contentKey.Version);
            return false;
        }
    }

    private YamlDocumentStore<LauncherContentTheme> CreateDocumentStore(string documentPath)
    {
        return new YamlDocumentStore<LauncherContentTheme>(documentPath, _atomicFileWriter, _documentLogger);
    }

}
