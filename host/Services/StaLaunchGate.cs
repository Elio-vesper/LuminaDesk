using System.Diagnostics;

namespace LuminaDesk.Services;

/// <summary>At most N independent native calls, no waiting queue. A stuck shell extension
/// can occupy one slot, but does not hold up unrelated launches. Never abort a native call:
/// keep its reservation until the actual worker exits, even if its caller stopped waiting.</summary>
internal sealed class StaLaunchGate
{
    private readonly int _capacity;
    private readonly object _sync = new();
    private readonly HashSet<string> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    [ThreadStatic] private static long? s_deadline;

    internal StaLaunchGate(int capacity) => _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
    internal static bool IsWorker => s_deadline.HasValue;
    internal static bool MayDispatch => s_deadline is not long deadline || Stopwatch.GetTimestamp() < deadline;

    internal bool TryRun(string key, int timeoutMs, Func<bool> action)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeoutMs);
        lock (_sync)
        {
            if (_inFlight.Count >= _capacity || !_inFlight.Add(key)) return false;
        }

        long deadline = Stopwatch.GetTimestamp() + (long)(timeoutMs * (Stopwatch.Frequency / 1000d));
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var thread = new Thread(() =>
            {
                bool ok = false;
                try
                {
                    s_deadline = deadline;
                    if (MayDispatch) ok = action();
                }
                catch (Exception) { /* Failure is returned to the caller. */ }
                finally
                {
                    s_deadline = null;
                    lock (_sync) _inFlight.Remove(key);
                    completion.TrySetResult(ok);
                }
            }) { IsBackground = true, Name = "LuminaDesk-ShellActivation" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        catch
        {
            lock (_sync) _inFlight.Remove(key);
            return false;
        }

        // TCS isn't disposed by the waiter. A delayed completion cannot signal a disposed wait handle.
        return completion.Task.Wait(timeoutMs) && completion.Task.Result;
    }
}
