using System;
using System.IO;
using GenLauncherGO.Shared.IO;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Shared.Persistence;

internal sealed class YamlDocumentStore<TDocument>
    where TDocument : class
{
    private readonly IAtomicFileWriter _atomicFileWriter;
    private readonly string _documentFilePath;

    private readonly ILogger<YamlDocumentStore<TDocument>> _logger;

    public YamlDocumentStore(
        string documentFilePath,
        IAtomicFileWriter atomicFileWriter,
        ILogger<YamlDocumentStore<TDocument>> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentFilePath);

        _documentFilePath = documentFilePath;
        _atomicFileWriter = atomicFileWriter ?? throw new ArgumentNullException(nameof(atomicFileWriter));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool DocumentExists => File.Exists(_documentFilePath);

    /// <summary>
    ///     Loads the document from disk.
    /// </summary>
    /// <returns>The loaded document, or <paramref name="defaultDocument" />.</returns>
    public TDocument Load(TDocument defaultDocument)
    {
        ArgumentNullException.ThrowIfNull(defaultDocument);

        if (!File.Exists(_documentFilePath))
        {
            return defaultDocument;
        }

        try
        {
            FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
                _documentFilePath,
                "YAML document paths");
            using TextReader reader = File.OpenText(_documentFilePath);
            return LauncherYamlContext.Deserializer.Deserialize<TDocument>(reader) ?? defaultDocument;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Failed to load {DocumentType} from {DocumentFileName}.",
                typeof(TDocument).Name,
                Path.GetFileName(_documentFilePath));
            return defaultDocument;
        }
    }

    /// <summary>
    ///     Saves the document to disk.
    /// </summary>
    /// <remarks>Persistence failures are logged and propagated to the caller.</remarks>
    public void Save(TDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        try
        {
            string yaml = LauncherYamlContext.Serializer.Serialize(document);
            _atomicFileWriter.WriteText(_documentFilePath, yaml);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to save {DocumentType} to {DocumentFileName}.",
                typeof(TDocument).Name,
                Path.GetFileName(_documentFilePath));
            throw;
        }
    }
}
