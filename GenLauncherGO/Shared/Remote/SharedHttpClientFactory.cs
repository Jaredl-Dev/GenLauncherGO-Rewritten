using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace GenLauncherGO.Shared.Remote;

internal static class SharedHttpClientFactory
{
    private static readonly SocketsHttpHandler _catalogHandler = CreateHandler();

    /// <summary>
    ///     Creates an HTTP client with its own pooled connections, no automatic decompression, and a GenLauncherGO user
    ///     agent.
    /// </summary>
    public static HttpClient Create(TimeSpan timeout)
    {
        return Create(CreateHandler(), timeout);
    }

    /// <summary>
    ///     Creates an HTTP client like <see cref="Create(TimeSpan)" /> that shares its connections with every other
    ///     catalog client.
    /// </summary>
    /// <remarks>
    ///     Startup checks the catalog server and then reads from it, so sharing saves a second connection to the same
    ///     server. Downloads keep their own connections, because large packages could use up the shared limit.
    /// </remarks>
    public static HttpClient CreateForCatalog(TimeSpan timeout)
    {
        return Create(_catalogHandler, timeout);
    }

    private static SocketsHttpHandler CreateHandler()
    {
        return new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(30),
            MaxConnectionsPerServer = 16,
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            PooledConnectionLifetime = TimeSpan.FromMinutes(15)
        };
    }

    private static HttpClient Create(SocketsHttpHandler handler, TimeSpan timeout)
    {
        HttpClient httpClient = new(handler)
        {
            Timeout = timeout
        };

        httpClient.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("GenLauncherGO", "1"));

        return httpClient;
    }
}
