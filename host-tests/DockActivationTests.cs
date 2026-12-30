using System.Threading;
using System.Threading.Tasks;
using LuminaDesk.Services;
using Xunit;

namespace LuminaDesk.Tests;

public sealed class DockActivationTests
{
    [Fact]
    public async Task SlowNativeCallDoesNotBlockOtherTargetsOrPermitLateDispatch()
    {
        var gate = new StaLaunchGate(2);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var finished = new ManualResetEventSlim();
        int dispatched = 0;
        var first = Task.Run(() => gate.TryRun("slow", 1200, () =>
        {
            entered.Set();
            try
            {
                release.Wait(10000);
                if (StaLaunchGate.MayDispatch) Interlocked.Increment(ref dispatched);
                return true;
            }
            finally { finished.Set(); }
        }));
        try
        {
            Assert.True(entered.Wait(5000));
            Assert.True(gate.TryRun("fast", 2000, () => Thread.CurrentThread.GetApartmentState() == ApartmentState.STA));
            Assert.False(await first);  // deadline is for the caller, not an unsafe thread abort
            Assert.False(gate.TryRun("SLOW", 1000, () => { Interlocked.Increment(ref dispatched); return true; }));
        }
        finally
        {
            release.Set();
            Assert.True(finished.Wait(5000));
        }
        Assert.Equal(0, Volatile.Read(ref dispatched));
    }

    [Fact]
    public async Task FullGateRefusesInsteadOfQueueingAndExceptionsFreeCapacity()
    {
        var gate = new StaLaunchGate(1);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        // The simulated shell call is intentionally blocking. It must not queue behind
        // the test runner's own workers while the test waits for its ready handshake.
        var running = Task.Factory.StartNew(() => gate.TryRun("a", 15000, () =>
        {
            entered.TrySetResult(true);
            return release.Wait(15000);
        }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        int rejectedCalls = 0;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(gate.TryRun("b", 1000, () => { Interlocked.Increment(ref rejectedCalls); return true; }));
        }
        finally { release.Set(); }
        Assert.True(await running);
        Assert.False(gate.TryRun("fail", 1000, () => throw new InvalidOperationException("simulated")));
        Assert.True(gate.TryRun("next", 1000, () => true));
        Assert.Equal(0, Volatile.Read(ref rejectedCalls));
    }
    [Fact]
    public void SwitchingForegroundBetweenThreeAppsDoesNotChangeRunningSnapshotSignature()
    {
        var a = new WindowAppDto(1, "A.exe", "A", "A", false, "");
        var b = new WindowAppDto(2, "B.exe", "B", "B", false, "");
        var c = new WindowAppDto(3, "C.exe", "C", "C", false, "");
        var otherA = new WindowAppDto(4, "A.exe", "A", "Second A window", false, "");
        var tray = Array.Empty<TrayProcessDto>();
        string Sig(params WindowAppDto[] windows) =>
            RunningAppsService.BuildSnapshotSignature(new RunningAppsSnapshot(windows, tray, false));
        Assert.Equal(Sig(a, b, c, otherA), Sig(c, b, a, otherA));
        Assert.Equal(Sig(a, b, c, otherA), Sig(b, a, c, otherA));
        Assert.NotEqual(Sig(a, b, c, otherA), Sig(otherA, b, c, a));
        Assert.NotEqual(Sig(a, b, c, otherA), Sig(a, b, c));
    }

    [Theory]
    [InlineData(true, true, false, false, true, true, true)]
    [InlineData(true, true, true, false, true, true, false)]
    [InlineData(true, false, false, false, true, true, false)]
    [InlineData(true, true, false, true, true, true, false)]
    [InlineData(true, true, false, false, false, true, false)]
    [InlineData(true, true, false, false, true, false, false)]
    [InlineData(false, true, false, false, true, true, false)]
    public void WeChatRestoreRequiresActualWindowAndResponsiveQueue(
        bool valid, bool visible, bool minimized, bool hung, bool foreground, bool responsive, bool expected)
    {
        Assert.Equal(expected, RunningAppsService.IsRestoredInteractiveWindow(valid, visible, minimized, hung, foreground, responsive));
    }
}
