using VTool.Core.Ports;
using VTool.Infrastructure.Update;
using Velopack;

namespace VTool.Infrastructure.Tests;

public sealed class VelopackApplicationUpdateServiceTests
{
    [Fact]
    public async Task Check_WhenNotInstalledDoesNotContactFeedOrOfferUpdate()
    {
        VelopackApp.Build().Run();
        var service = new VelopackApplicationUpdateService();

        var result = await service.CheckAsync();

        Assert.False(service.IsInstalled);
        Assert.Equal(ApplicationUpdateAvailability.NotInstalled, result.Availability);
        Assert.False(string.IsNullOrWhiteSpace(result.CurrentVersion));
        Assert.Null(result.AvailableVersion);
    }

    [Fact]
    public async Task Download_RequiresAPreviouslyDiscoveredUpdate()
    {
        var service = new VelopackApplicationUpdateService();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.DownloadAsync());

        Assert.Contains("checked", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
