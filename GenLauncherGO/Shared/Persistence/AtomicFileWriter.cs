using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Shared.IO;

namespace GenLauncherGO.Shared.Persistence;

/// <summary>
///     Writes complete text files through a same-directory temporary file and atomic commit.
/// </summary>
internal sealed class AtomicFileWriter
{
    /// <summary>
    ///     Writes and durably flushes a temporary file before atomically committing it to the destination path.
    /// </summary>
    public void WriteText(string destinationPath, string contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        (string fullDestinationPath, string temporaryPath) = PrepareWrite(destinationPath);
        try
        {
            WriteTemporaryFile(temporaryPath, contents);
            CommitTemporaryFile(temporaryPath, fullDestinationPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    /// <summary>
    ///     Writes and durably flushes a temporary file asynchronously before atomically committing it to the destination path.
    /// </summary>
    /// <param name="destinationPath">The final document path.</param>
    /// <param name="writeTemporaryFileAsync">
    ///     The operation that writes the complete document to the temporary stream and leaves the stream open.
    /// </param>
    /// <param name="cancellationToken">
    ///     A token that cancels temporary-file writing and flushing. The final atomic commit is not cancellable once started.
    /// </param>
    public async Task WriteAsync(
        string destinationPath,
        Func<Stream, CancellationToken, Task> writeTemporaryFileAsync,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writeTemporaryFileAsync);
        cancellationToken.ThrowIfCancellationRequested();
        (string fullDestinationPath, string temporaryPath) = PrepareWrite(destinationPath);
        try
        {
            await WriteTemporaryFileAsync(
                    temporaryPath,
                    writeTemporaryFileAsync,
                    cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            // Once the atomic replace or move begins, it must run to completion so callers never observe
            // an ambiguous destination state.
            CommitTemporaryFile(temporaryPath, fullDestinationPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    /// <summary>
    ///     Writes to a temporary sibling path and atomically publishes it only when the destination is still missing.
    /// </summary>
    /// <returns><see langword="true" /> when this call published the file; otherwise, <see langword="false" />.</returns>
    public async Task<bool> WriteFileIfMissingAsync(
        string destinationPath,
        Func<string, CancellationToken, Task> writeTemporaryFileAsync,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writeTemporaryFileAsync);
        cancellationToken.ThrowIfCancellationRequested();
        (string fullDestinationPath, string temporaryPath) = PrepareWrite(destinationPath);
        if (File.Exists(fullDestinationPath))
        {
            return false;
        }

        try
        {
            await writeTemporaryFileAsync(temporaryPath, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return CommitTemporaryFileIfMissing(temporaryPath, fullDestinationPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static (string DestinationPath, string TemporaryPath) PrepareWrite(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        string fullDestinationPath = LexicalPath.NormalizeFullPath(destinationPath);
        string destinationDirectory = Path.GetDirectoryName(fullDestinationPath)
                                      ?? throw new InvalidOperationException(
                                          "Atomic document paths must have a parent directory.");
        FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
            destinationDirectory,
            "Atomic document directories");
        Directory.CreateDirectory(destinationDirectory);
        FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
            destinationDirectory,
            "Atomic document directories");
        FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
            fullDestinationPath,
            "Atomic document paths");

        string temporaryPath = Path.Combine(
            destinationDirectory,
            $".{Path.GetFileName(fullDestinationPath)}.{Guid.NewGuid():N}.tmp");
        return (fullDestinationPath, temporaryPath);
    }

    private static void WriteTemporaryFile(string temporaryPath, string contents)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(contents);
        using FileStream stream = new(
            temporaryPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            4096,
            FileOptions.WriteThrough);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush(true);
    }

    private static async Task WriteTemporaryFileAsync(
        string temporaryPath,
        Func<Stream, CancellationToken, Task> writeTemporaryFileAsync,
        CancellationToken cancellationToken)
    {
        await using FileStream stream = new(
            temporaryPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await writeTemporaryFileAsync(stream, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        // FlushAsync drains managed buffers with cancellation support. Flush(true) retains the existing
        // durable-to-disk guarantee before the atomic commit.
        stream.Flush(true);
    }

    private static void CommitTemporaryFile(string temporaryPath, string destinationPath)
    {
        FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
            destinationPath,
            "Atomic document paths");
        if (File.Exists(destinationPath))
        {
            File.Replace(temporaryPath, destinationPath, null, true);
            return;
        }

        try
        {
            File.Move(temporaryPath, destinationPath);
        }
        catch (IOException) when (File.Exists(destinationPath))
        {
            File.Replace(temporaryPath, destinationPath, null, true);
        }
    }

    private static bool CommitTemporaryFileIfMissing(string temporaryPath, string destinationPath)
    {
        FileSystemPathSafety.EnsureExistingPathChainHasNoReparsePoints(
            destinationPath,
            "Atomic file paths");
        if (File.Exists(destinationPath))
        {
            return false;
        }

        try
        {
            File.Move(temporaryPath, destinationPath);
            return true;
        }
        catch (IOException) when (File.Exists(destinationPath))
        {
            return false;
        }
    }
}
