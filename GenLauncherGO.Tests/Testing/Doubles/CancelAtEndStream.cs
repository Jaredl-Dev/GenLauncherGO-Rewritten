using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GenLauncherGO.Tests.Testing.Doubles;

/// <summary>
///     Serves its bytes, then cancels the operation reading them at the moment the transfer ends.
/// </summary>
internal sealed class CancelAtEndStream : MemoryStream
{
    private readonly CancellationTokenSource _cancellation;

    public CancelAtEndStream(byte[] payload, CancellationTokenSource cancellation)
        : base(payload, false)
    {
        _cancellation = cancellation;
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        int bytesRead = await base.ReadAsync(buffer, cancellationToken);
        if (bytesRead == 0)
        {
            await _cancellation.CancelAsync();
        }

        return bytesRead;
    }
}
