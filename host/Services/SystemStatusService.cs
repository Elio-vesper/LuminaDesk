using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace LuminaDesk.Services;

public sealed record SystemStatusDto(
    string ActiveApp,
    int? BatteryPct,
    bool BatteryCharging,
    bool NetworkOnline);

public sealed class SystemStatusService : IDisposable
{
    private readonly Func<HashSet<IntPtr>> _ownHwndsProvider;
    private readonly System.Threading.Timer _timer;
    private SystemStatusDto _last = new("", null, false, true);
    private bool _disposed;

    public event Action<SystemStatusDto>? Changed;

    public SystemStatusService(Func<HashSet<IntPtr>> ownHwndsProvider)
    {
        _ownHwndsProvider = ownHwndsProvider;
        _timer = new System.Threading.Timer(_ => Poll(), null, 800, 1200);
    }

    public SystemStatusDto QueryNow()
    {
        string activeApp = "";
        var fg = GetForegroundWindow();
        if (fg != IntPtr.Zero && !_ownHwndsProvider().Contains(fg))
        {
            GetWindowThreadProcessId(fg, out var pid);
            if (pid > 0)
            {
                var exePath = RunningAppsService.TryGetProcessPath((int)pid);
                if (!ProcessFilter.IsIgnoredSystemProcess(exePath))
                {
                    try
                    {
                        var info = FileVersionInfo.GetVersionInfo(exePath);
                        activeApp = !string.IsNullOrWhiteSpace(info.FileDescription)
                            ? info.FileDescription.Trim()
                            : !string.IsNullOrWhiteSpace(info.ProductName)
                                ? info.ProductName.Trim()
                                : Path.GetFileNameWithoutExtension(exePath);
                    }
                    catch
                    {
                        activeApp = Path.GetFileNameWithoutExtension(exePath);
                    }
                }
            }
        }

        int? batteryPct = null;
        bool charging = false;
        try
        {
            var ps = SystemInformation.PowerStatus;
            if ((ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 &&
                ps.BatteryLifePercent >= 0f && ps.BatteryLifePercent <= 1f)
            {
                batteryPct = (int)Math.Round(ps.BatteryLifePercent * 100);
                charging = ps.PowerLineStatus == PowerLineStatus.Online;
            }
        }
        catch
        {
            // Desktop PCs without battery report null cleanly.
        }

        bool online = true;
        try
        {
            online = NetworkInterface.GetIsNetworkAvailable();
        }
        catch
        {
            // Ignore.
        }

        return new SystemStatusDto(activeApp, batteryPct, charging, online);
    }

    private void Poll()
    {
        if (_disposed) return;
        try
        {
            var next = QueryNow();
            if (next != _last)
            {
                _last = next;
                Changed?.Invoke(next);
            }
        }
        catch
        {
            // Ignore.
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}
