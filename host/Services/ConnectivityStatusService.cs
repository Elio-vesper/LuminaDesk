using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Windows.Devices.Radios;

namespace LuminaDesk.Services;

public sealed record ConnectivityStatusDto(
    bool WifiOn,
    bool BluetoothOn,
    bool HasBluetoothRadio,
    string WifiLabel);

public sealed class ConnectivityStatusService : IDisposable
{
    private readonly System.Threading.Timer _timer;
    private ConnectivityStatusDto _last = new(true, false, false, "");
    private bool _disposed;
    private int _polling;

    public event Action<ConnectivityStatusDto>? Changed;

    public ConnectivityStatusService()
    {
        // Defer first network/radio probe off the startup UI thread.
        _last = new ConnectivityStatusDto(true, false, false, "");
        _timer = new System.Threading.Timer(_ => _ = PollAsync(), null, 1200, 5000);
    }

    public ConnectivityStatusDto Latest => _last;

    public async Task<ConnectivityStatusDto> QueryNowAsync()
    {
        var (wifiUp, label) = QueryWifiState();
        var (radioWifiOn, hasWifiRadio, btOn, hasBt) = await QueryRadiosAsync();
        bool effectiveWifi = hasWifiRadio ? radioWifiOn : wifiUp;
        var dto = new ConnectivityStatusDto(effectiveWifi, btOn, hasBt, effectiveWifi ? label : "");
        _last = dto;
        return dto;
    }

    public async Task<ConnectivityStatusDto> ToggleWifiAsync()
    {
        bool toggled = await TryToggleRadioAsync(RadioKind.WiFi);
        if (!toggled)
        {
            OpenQuickSettingsFlyout();
        }
        await Task.Delay(250);
        var next = await QueryNowAsync();
        Changed?.Invoke(next);
        return next;
    }

    public async Task<ConnectivityStatusDto> ToggleBluetoothAsync()
    {
        bool toggled = await TryToggleRadioAsync(RadioKind.Bluetooth);
        if (!toggled)
        {
            OpenWindowsConnectivitySettings("bluetooth");
        }
        await Task.Delay(250);
        var next = await QueryNowAsync();
        Changed?.Invoke(next);
        return next;
    }

    private static async Task<bool> TryToggleRadioAsync(RadioKind kind)
    {
        try
        {
            var access = await Radio.RequestAccessAsync().AsTask();
            if (access != RadioAccessStatus.Allowed) return false;
            var radios = await Radio.GetRadiosAsync().AsTask();
            foreach (var r in radios)
            {
                if (r.Kind != kind) continue;
                var target = r.State == RadioState.On ? RadioState.Off : RadioState.On;
                var status = await r.SetStateAsync(target).AsTask();
                return status == RadioAccessStatus.Allowed;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static (bool Up, string Label) QueryWifiState()
    {
        try
        {
            string fallbackLabel = "";
            bool anyUp = false;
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
                    return (true, nic.Name);
                }
                if (string.IsNullOrEmpty(fallbackLabel)) fallbackLabel = nic.Name;
            }
            return (anyUp, fallbackLabel);
        }
        catch
        {
            return (NetworkInterface.GetIsNetworkAvailable(), "");
        }
    }

    private static async Task<(bool WifiOn, bool HasWifi, bool BtOn, bool HasBt)> QueryRadiosAsync()
    {
        try
        {
            var radios = await Radio.GetRadiosAsync().AsTask();
            bool wifiOn = false, hasWifi = false, btOn = false, hasBt = false;
            foreach (var r in radios)
            {
                if (r.Kind == RadioKind.WiFi)
                {
                    hasWifi = true;
                    wifiOn = r.State == RadioState.On;
                }
                else if (r.Kind == RadioKind.Bluetooth)
                {
                    hasBt = true;
                    btOn = r.State == RadioState.On;
                }
            }
            return (wifiOn, hasWifi, btOn, hasBt);
        }
        catch
        {
            return (false, false, false, false);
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

    public static void OpenQuickSettingsFlyout()
    {
        try
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_A, 0, 0, UIntPtr.Zero);
            keybd_event(VK_A, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch
        {
            OpenWindowsConnectivitySettings("wifi");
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

    private const byte VK_LWIN = 0x5B;
    private const byte VK_A = 0x41;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
