using System;
using System.Threading;
using System.Threading.Tasks;

namespace GenLauncherGO.Shared.Remote;

internal interface IResumableFileDownloader
{
    Task DownloadFileAsync(
        DownloadFileRequest request,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken);
}
