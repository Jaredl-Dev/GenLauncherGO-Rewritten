using System;
using System.Collections.Generic;
using System.IO;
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
        RecordingUnavailableYamlReader reader = new();
        using ServiceProvider provider = CreateProvider(paths, reader);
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
        RecordingUnavailableYamlReader reader = new();
        using ServiceProvider provider = CreateProvider(paths, reader);
        ILauncherContentCatalog catalog = provider.GetRequiredService<ILauncherContentCatalog>();
        await catalog.InitDataAsync(paths, TestContext.Current.CancellationToken);
        LauncherContent selected = catalog.Data.FindContent(version.ContentKey)!;
        selected.IsSelected = true;
        reader.OnRequest = cancellation.Cancel;

        Func<Task> act = () => catalog.InitDataAsync(paths, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        catalog.Data.GetSelectedMod().Should().BeSameAs(selected);
        catalog.Data.FindContent(version.ContentKey).Should().BeSameAs(selected);
        Uri catalogUri = LauncherApplicationDefaults.GetCatalogUri(paths.Game);
        reader.Requests.Should().Equal(catalogUri, catalogUri);
    }

    private static LauncherContentVersion InstallVersion(LauncherPaths paths)
    {
        LauncherContentVersion version = TestLauncherContent.Version(installed: true);
        TestLauncherContent.InstallFiles(paths, version);
        return version;
    }

    private static ServiceProvider CreateProvider(LauncherPaths paths, IRemoteYamlDocumentReader reader)
    {
        LauncherRuntimeContext runtime = new(TestLauncherPaths.CreateRuntimePathContext(paths), "1.0.0-test");
        ServiceCollection services = LauncherApplicationHost.CreateServiceCollection(
            runtime,
            Substitute.For<ILauncherHostEnvironmentService>(),
            new FakeStringLocalizer());
        services.AddSingleton(reader);
        return services.BuildServiceProvider();
    }

    private sealed class RecordingUnavailableYamlReader : IRemoteYamlDocumentReader
    {
        public Action? OnRequest { get; set; }

        public List<Uri> Requests { get; } = [];

        public Task<T> ReadYamlAsync<T>(Uri documentUri, CancellationToken cancellationToken)
        {
            Requests.Add(documentUri);
            OnRequest?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromException<T>(new IOException("The remote catalog is unavailable."));
        }
    }
}
