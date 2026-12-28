using System.Diagnostics;
using System.Net.NetworkInformation;
using Windows.Devices.Radios;

namespace LuminaDesk.Services;

public sealed record ConnectivityStatusDto(
    bool WifiOn,
    bool BluetoothOn,
    bool HasBluetoothRadio);

public sealed class ConnectivityStatusService : IDisposable
{
    private readonly System.Threading.Timer _timer;
    private ConnectivityStatusDto _last = new(true, false, false);
    private bool _disposed;
    private int _polling;

    public event Action<ConnectivityStatusDto>? Changed;

    public ConnectivityStatusService()
    {
        _last = new ConnectivityStatusDto(QueryWifiConnected(), false, false);
        _timer = new System.Threading.Timer(_ => _ = PollAsync(), null, 800, 5000);
    }

    public ConnectivityStatusDto Latest => _last;

    public async Task<ConnectivityStatusDto> QueryNowAsync()
    {
        bool wifi = QueryWifiConnected();
        var (btOn, hasBt) = await QueryBluetoothAsync();
        var dto = new ConnectivityStatusDto(wifi, btOn, hasBt);
        _last = dto;
        return dto;
    }

    public static bool QueryWifiConnected()
    {
        try
        {
            bool anyUp = false;
            bool wifiUp = false;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                {
                    continue;
                }
                anyUp = true;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                {
                    wifiUp = true;
                }
            }
            return wifiUp || anyUp;
        }
        catch
        {
            return NetworkInterface.GetIsNetworkAvailable();
        }
    }

    private static async Task<(bool On, bool HasRadio)> QueryBluetoothAsync()
    {
        try
        {
            var radios = await Radio.GetRadiosAsync().AsTask();
            foreach (var r in radios)
            {
                if (r.Kind == RadioKind.Bluetooth)
                {
                    return (r.State == RadioState.On, true);
                }
            }
            return (false, false);
        }
        catch
        {
            return (false, false);
        }
    }

    private async Task PollAsync()
    {
        if (_disposed || Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            var prev = _last;
            var next = await QueryNowAsync();
            if (next != prev)
            {
                Changed?.Invoke(next);
            }
        }
        catch
        {
            // Keep resilient.
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    public static void OpenWindowsConnectivitySettings(string target)
    {
        var uri = target switch
        {
            "bluetooth" => "ms-settings:bluetooth",
            "wifi" => "ms-settings:network-wifi",
            _ => "ms-settings:network",
        };
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }
        catch
        {
            // Ignore shell failures.
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
