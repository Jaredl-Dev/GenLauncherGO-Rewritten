using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Updating;
using GenLauncherGO.Features.Updating.S3;
using GenLauncherGO.Shared.Remote;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Features.Updating;

public sealed class ManagedPackageSourceResolverTests
{
    [Fact]
    public async Task GetTotalBytesAsync_TransientMetadataFailure_RetriesOnNextLookupAsync()
    {
        Uri downloadUri = new("https://example.test/sample.gib");
        LauncherContentVersion version = TestLauncherContent.Version(
            simpleDownloadLink: downloadUri.AbsoluteUri);
        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => throw new HttpRequestException("Transient failure"));
        handler.Enqueue(_ =>
        {
            HttpResponseMessage response = new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[6]) };
            response.Content.Headers.ContentDisposition =
                new ContentDispositionHeaderValue("attachment") { FileName = "sample.gib" };
            return response;
        });
        using HttpClient httpClient = new(handler);
        ManagedPackageSourceResolver resolver = new(
            new HttpDownloadFileMetadataReader(httpClient),
            new S3ObjectManifestReader(httpClient, NullLogger<S3ObjectManifestReader>.Instance),
            NullLogger<ManagedPackageSourceResolver>.Instance);

        long? first = await resolver.GetTotalBytesAsync(version, CancellationToken.None);
        long? second = await resolver.GetTotalBytesAsync(version, CancellationToken.None);

        first.Should().BeNull();
        second.Should().Be(6);
        handler.Requests.Select(request => request.RequestUri).Should().Equal(downloadUri, downloadUri);
    }
}
