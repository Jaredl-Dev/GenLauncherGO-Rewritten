using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Shared.Persistence;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Shared.Remote;

internal sealed class HttpRemoteAssetDownloader
{
    private readonly ResumableHttpFileDownloader _fileDownloader;
    private readonly AtomicFileWriter _atomicFileWriter;
    private readonly ILogger<HttpRemoteAssetDownloader> _logger;

    public HttpRemoteAssetDownloader(
        ResumableHttpFileDownloader fileDownloader,
        AtomicFileWriter atomicFileWriter,
        ILogger<HttpRemoteAssetDownloader> logger)
    {
        _fileDownloader = fileDownloader;
        _atomicFileWriter = atomicFileWriter;
        _logger = logger;
    }

    /// <summary>
    ///     Downloads a remote asset to a temporary file and atomically moves it into place when the final file is missing.
    /// </summary>
    public async Task DownloadIfMissingAsync(
        Uri sourceUri,
        string destinationFilePath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFilePath);

        if (File.Exists(destinationFilePath))
        {
            return;
        }

        string legacyTemporaryFilePath = destinationFilePath + ".download";
        if (File.Exists(legacyTemporaryFilePath))
        {
            File.Delete(legacyTemporaryFilePath);
            _logger.LogDebug(
                "Deleted stale remote asset download file {FileName}.",
                Path.GetFileName(legacyTemporaryFilePath));
        }

        // No retries: startup waits for every picture, and a missing one is downloaded again at a later start.
        bool committed = await _atomicFileWriter.WriteFileIfMissingAsync(
            destinationFilePath,
            (temporaryFilePath, token) => _fileDownloader.DownloadFileAsync(
                new DownloadFileRequest(sourceUri, temporaryFilePath, Resume: false, Retry: false),
                null,
                token),
            cancellationToken).ConfigureAwait(false);
        if (committed)
        {
            _logger.LogDebug(
                "Downloaded remote asset {FileName} from {Host}.",
                    Path.GetFileName(destinationFilePath),
                    sourceUri.Host);
        }
    }
}
