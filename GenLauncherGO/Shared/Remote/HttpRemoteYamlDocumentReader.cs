using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Shared.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Shared.Remote;

/// <summary>
///     Reads YAML documents over HTTP.
/// </summary>
internal sealed class HttpRemoteYamlDocumentReader : IRemoteYamlDocumentReader
{
    private static readonly HttpClient _sharedHttpClient =
        SharedHttpClientFactory.CreateForCatalog(TimeSpan.FromSeconds(60));

    private readonly HttpClient _httpClient;
    private readonly ILogger<HttpRemoteYamlDocumentReader> _logger;

    public HttpRemoteYamlDocumentReader(
        HttpClient? httpClient = null,
        ILogger<HttpRemoteYamlDocumentReader>? logger = null)
    {
        _httpClient = httpClient ?? _sharedHttpClient;
        _logger = logger ?? NullLogger<HttpRemoteYamlDocumentReader>.Instance;
    }

    public async Task<T> ReadYamlAsync<T>(Uri documentUri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documentUri);

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, documentUri);

            // Reads the whole body here, because the client's timeout stops applying once SendAsync returns.
            using HttpResponseMessage response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseContentRead,
                cancellationToken).ConfigureAwait(false);

            response.EnsureSuccessStatusCode();

            await using Stream contentStream = await response.Content.ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            using StreamReader reader = new(contentStream);

            return LauncherYamlContext.Deserializer.Deserialize<T>(reader);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "Failed to read remote YAML document from {Scheme}://{Host}.",
                documentUri.Scheme,
                documentUri.Host);
            throw;
        }
    }
}
