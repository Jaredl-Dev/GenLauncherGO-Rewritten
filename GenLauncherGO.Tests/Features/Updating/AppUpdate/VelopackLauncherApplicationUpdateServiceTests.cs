using System;
using System.Threading;
using System.Threading.Tasks;
using GenLauncherGO.Features.Updating.AppUpdate;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Features.Updating.AppUpdate;

public sealed class VelopackLauncherApplicationUpdateServiceTests
{
    [Fact]
    public async Task CheckAndDownloadUpdateAsyncWhenDisabled_DoesNotContactUpdateSourceAsync()
    {
        int checkCount = 0;
        VelopackLauncherApplicationUpdateService service = CreateService(
            false,
            _ =>
            {
                checkCount++;
                return Task.FromResult<string?>("1.2.0");
            });

        string? version = await service.CheckAndDownloadUpdateAsync(CancellationToken.None);

        version.Should().BeNull();
        checkCount.Should().Be(0);
    }

    [Fact]
    public async Task CheckAndDownloadUpdateAsync_ReturnsDownloadedVersionAsync()
    {
        VelopackLauncherApplicationUpdateService service = CreateService(
            true,
            _ => Task.FromResult<string?>("1.2.0"));

        string? version = await service.CheckAndDownloadUpdateAsync(CancellationToken.None);

        version.Should().Be("1.2.0");
    }

    [Fact]
    public async Task CheckAndDownloadUpdateAsyncWhenCheckFails_StaysSilentAsync()
    {
        int checkCount = 0;
        VelopackLauncherApplicationUpdateService service = CreateService(
            true,
            _ =>
            {
                checkCount++;
                throw new InvalidOperationException("offline");
            });

        string? version = await service.CheckAndDownloadUpdateAsync(CancellationToken.None);

        version.Should().BeNull();
        checkCount.Should().Be(1);
    }

    [Fact]
    public async Task CheckAndDownloadUpdateAsyncWithPendingUpdate_ReturnsItWithoutAnotherNetworkCheckAsync()
    {
        int checkCount = 0;
        VelopackLauncherApplicationUpdateService service = CreateService(
            true,
            _ =>
            {
                checkCount++;
                return Task.FromResult<string?>(null);
            },
            () => "1.2.0");

        string? version = await service.CheckAndDownloadUpdateAsync(CancellationToken.None);

        version.Should().Be("1.2.0");
        checkCount.Should().Be(0);
    }

    private static VelopackLauncherApplicationUpdateService CreateService(
        bool updatesEnabled,
        Func<CancellationToken, Task<string?>> checkAndDownloadUpdateAsync,
        Func<string?>? getPendingUpdateVersion = null)
    {
        return new VelopackLauncherApplicationUpdateService(
            updatesEnabled,
            checkAndDownloadUpdateAsync,
            () => true,
            NullLogger<VelopackLauncherApplicationUpdateService>.Instance,
            getPendingUpdateVersion);
    }
}
