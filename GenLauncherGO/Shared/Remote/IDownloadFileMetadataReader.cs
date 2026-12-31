using System;
using System.Threading;
using System.Threading.Tasks;

namespace GenLauncherGO.Shared.Remote;

internal interface IDownloadFileMetadataReader
{
    Task<DownloadFileMetadata> ReadMetadataAsync(
        Uri downloadUri,
        CancellationToken cancellationToken);
}
