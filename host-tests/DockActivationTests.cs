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
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var running = Task.Run(() => gate.TryRun("a", 5000, () =>
        {
            entered.Set();
            return release.Wait(5000);
        }));
        int rejectedCalls = 0;
        try
        {
            Assert.True(entered.Wait(4000));
            Assert.False(gate.TryRun("b", 1000, () => { Interlocked.Increment(ref rejectedCalls); return true; }));
        }
        finally { release.Set(); }
        Assert.True(await running);
        Assert.False(gate.TryRun("fail", 1000, () => throw new InvalidOperationException("simulated")));
        Assert.True(gate.TryRun("next", 1000, () => true));
        Assert.Equal(0, Volatile.Read(ref rejectedCalls));
    }
}
