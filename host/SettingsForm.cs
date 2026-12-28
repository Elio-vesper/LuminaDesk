using System.Drawing;
using System.Runtime.InteropServices;
using LuminaDesk.Services;

namespace LuminaDesk;

public sealed class SettingsForm : WebSurfaceForm
{
    private bool _allowClose;

    public SettingsForm()
    {
        FormBorderStyle = FormBorderStyle.Sizable;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        Text = "LuminaDesk 控制中心";
        Size = new Size(940, 660);
        MinimumSize = new Size(760, 520);
        BackColor = Color.FromArgb(14, 17, 23);
        WebView.DefaultBackgroundColor = Color.FromArgb(14, 17, 23);
    }

    protected override bool UseTransparentFrame => false;

    public void AllowRealClose() => _allowClose = true;

    public void UpdateTitle(string locale)
    {
        if (IsDisposed) return;
        Text = locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? "LuminaDesk 控制中心"
            : "LuminaDesk Control Center";
    }

    public void OpenOrFocus(string section = "island")
    {
        if (IsDisposed) return;
        if (!Visible)
        {
            Show();
        }
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
        PerformLayout();
        WebView.BringToFront();
        RunningAppsService.ForceFocusWindow(Handle);
        PostEvent("settings.navigate", new { section });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        _ = DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
