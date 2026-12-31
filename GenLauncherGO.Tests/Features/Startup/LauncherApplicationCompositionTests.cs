using System;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Startup;
using GenLauncherGO.Shared.Dialogs;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace GenLauncherGO.Tests.Features.Startup;

public sealed class LauncherApplicationCompositionTests
{
    [Fact]
    public void CreateServiceCollection_BuildsCompleteValidatedApplicationGraph()
    {
        using TestDirectory directory = new();
        LauncherPaths paths = TestLauncherPaths.Create(directory);
        LauncherRuntimeContext runtimeContext = TestLauncherRuntimeContext.Create(paths);
        ILauncherHostEnvironmentService hostEnvironmentService =
            Substitute.For<ILauncherHostEnvironmentService>();

        ServiceCollection services = LauncherApplicationHost.CreateServiceCollection(
            runtimeContext,
            hostEnvironmentService,
            new FakeStringLocalizer());

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        provider.GetRequiredService<LauncherRuntimeContext>().Should().BeSameAs(runtimeContext);
        provider.GetRequiredService<IStartupDialogService>().Should().BeOfType<AvaloniaStartupDialogService>();

        // Build validation cannot look inside the tile factory, and the main window cannot open without tiles.
        LauncherContent content = new(TestLauncherContent.Version(type: ModificationType.Patch, parentContentName: "ShockWave"));
        provider.GetRequiredService<Func<LauncherContent, ModificationViewModel>>()(content)
            .ContainerModification.Should().BeSameAs(content);
    }
}
