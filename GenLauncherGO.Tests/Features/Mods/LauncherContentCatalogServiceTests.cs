using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Startup;
using GenLauncherGO.Shared.Remote;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace GenLauncherGO.Tests.Features.Mods;

public sealed class LauncherContentCatalogServiceTests
{
    [Fact]
    public async Task InitDataAsync_WhenOffline_LoadsInstalledContentAsync()
    {
        using TestDirectory directory = new();
        LauncherPaths paths = TestLauncherPaths.Create(directory);
        LauncherContentVersion version = InstallVersion(paths);
        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => throw new HttpRequestException("The remote catalog is unavailable."));
        using ServiceProvider provider = CreateProvider(paths, handler);
        ILauncherContentCatalog catalog = provider.GetRequiredService<ILauncherContentCatalog>();

        await catalog.InitDataAsync(paths, TestContext.Current.CancellationToken);

        catalog.Data.FindContent(version.ContentKey).Should().NotBeNull();
        catalog.Data.FindContent(version.ContentKey)!.Installed.Should().BeTrue();
        catalog.RepositoryModificationNames.Should().BeNull();
    }

    [Fact]
    public async Task InitDataAsync_FailedReinitialization_RestoresPreviousCatalogAndSelectionAsync()
    {
        using TestDirectory directory = new();
        LauncherPaths paths = TestLauncherPaths.Create(directory);
        LauncherContentVersion version = InstallVersion(paths);
        using CancellationTokenSource cancellation = new();
        QueueHttpMessageHandler handler = new();
        handler.Enqueue(_ => throw new HttpRequestException("The remote catalog is unavailable."));
        handler.Enqueue(_ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });
        using ServiceProvider provider = CreateProvider(paths, handler);
        ILauncherContentCatalog catalog = provider.GetRequiredService<ILauncherContentCatalog>();
        await catalog.InitDataAsync(paths, TestContext.Current.CancellationToken);
        LauncherContent selected = catalog.Data.FindContent(version.ContentKey)!;
        selected.IsSelected = true;

        Func<Task> act = () => catalog.InitDataAsync(paths, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        catalog.Data.GetSelectedMod().Should().BeSameAs(selected);
        catalog.Data.FindContent(version.ContentKey).Should().BeSameAs(selected);
        Uri catalogUri = LauncherApplicationDefaults.GetCatalogUri(paths.Game);
        handler.Requests.Select(request => request.RequestUri).Should().Equal(catalogUri, catalogUri);
    }

    private static LauncherContentVersion InstallVersion(LauncherPaths paths)
    {
        LauncherContentVersion version = TestLauncherContent.Version(installed: true);
        TestLauncherContent.InstallFiles(paths, version);
        return version;
    }

    private static ServiceProvider CreateProvider(LauncherPaths paths, QueueHttpMessageHandler handler)
    {
        LauncherRuntimeContext runtime = new(TestLauncherPaths.CreateRuntimePathContext(paths), "1.0.0-test");
        ServiceCollection services = LauncherApplicationHost.CreateServiceCollection(
            runtime,
            Substitute.For<ILauncherHostEnvironmentService>(),
            new FakeStringLocalizer());
        services.AddSingleton(new HttpRemoteYamlDocumentReader(new HttpClient(handler)));
        return services.BuildServiceProvider();
    }
}
