using LuminaDesk.Services;
using Xunit;

namespace LuminaDesk.Tests;

public class StabilityRecoveryTests
{
    [Theory]
    [InlineData(19, false, true, 2000, 20)]
    [InlineData(19, true, true, 2000, 0)]
    [InlineData(19, false, false, 2000, 0)]
    [InlineData(19, false, true, 120000, 0)]
    public void OnlyContinuousInteractiveMissesCount(int missed, bool pulse, bool interactive, long gap, int expected)
        => Assert.Equal(expected, WatchdogSupervisor.CountMissedPulses(missed, pulse, interactive, gap));

    [Fact]
    public async Task UnavailableDesktopDispatcherCompletesWithoutHanging()
    {
        using var host = new DesktopSurfaceHost();
        Assert.False(await host.CopyFileToClipboardAsync("unused").WaitAsync(TimeSpan.FromSeconds(1)));
        Assert.False(await host.ReclaimIdleMemoryAsync(false).WaitAsync(TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task DisposedDesktopDispatcherCompletesWithoutHanging()
    {
        var host = new DesktopSurfaceHost();
        host.Dispose();
        Assert.False(await host.CopyFileToClipboardAsync("unused").WaitAsync(TimeSpan.FromSeconds(1)));
    }
}
