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

    [Theory]
    [InlineData(false, true, true, true, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, true, true, false, false)]
    [InlineData(true, true, true, true, true)]
    public void DoNotHideWindowsIconsWithoutUsableReplacement(bool ready, bool on, bool attached, bool requested, bool expected)
        => Assert.Equal(expected, StateHub.ShouldHideNativeIcons(ready, on, attached, requested));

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
