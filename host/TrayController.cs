using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LuminaDesk;

public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _itemOpenPanel;
    private readonly ToolStripMenuItem _itemOpenSettings;
    private readonly ToolStripMenuItem _itemDnd;
    private readonly ToolStripMenuItem _itemLockLayout;
    private readonly ToolStripMenuItem _itemResetLayout;
    private readonly ToolStripMenuItem _itemToggleIcons;
    private readonly ToolStripMenuItem _itemRestoreShell;
    private readonly ToolStripMenuItem _itemStartup;
    private readonly ToolStripMenuItem _itemReset;
    private readonly ToolStripMenuItem _itemExit;
    private readonly Icon _icon;

    public TrayController(
        string initialLocale,
        bool startupEnabled,
        bool desktopLocked,
        Action onOpenPanel,
        Action onOpenSettings,
        Action onToggleDnd,
        Action<bool> onToggleDesktopLocked,
        Action onResetDesktopLayout,
        Action onToggleDesktopIcons,
        Action onRestoreNativeShell,
        Action<bool> onToggleStartup,
        Action onResetAppearance,
        Action onExit)
    {
        _icon = CreateBrandedIcon();
        _menu = new ContextMenuStrip();

        _itemOpenPanel = new ToolStripMenuItem();
        _itemOpenPanel.Click += (_, _) => onOpenPanel();

        _itemOpenSettings = new ToolStripMenuItem();
        _itemOpenSettings.Click += (_, _) => onOpenSettings();

        _itemDnd = new ToolStripMenuItem();
        _itemDnd.Click += (_, _) => onToggleDnd();

        _itemLockLayout = new ToolStripMenuItem { CheckOnClick = true, Checked = desktopLocked };
        _itemLockLayout.Click += (_, _) => onToggleDesktopLocked(_itemLockLayout.Checked);

        _itemResetLayout = new ToolStripMenuItem();
        _itemResetLayout.Click += (_, _) => onResetDesktopLayout();

        _itemToggleIcons = new ToolStripMenuItem();
        _itemToggleIcons.Click += (_, _) => onToggleDesktopIcons();

        _itemRestoreShell = new ToolStripMenuItem();
        _itemRestoreShell.Click += (_, _) => onRestoreNativeShell();

        _itemStartup = new ToolStripMenuItem { CheckOnClick = true, Checked = startupEnabled };
        _itemStartup.Click += (_, _) => onToggleStartup(_itemStartup.Checked);

        _itemReset = new ToolStripMenuItem();
        _itemReset.Click += (_, _) => onResetAppearance();

        _itemExit = new ToolStripMenuItem();
        _itemExit.Click += (_, _) => onExit();

        _menu.Items.AddRange(new ToolStripItem[]
        {
            _itemOpenPanel,
            _itemOpenSettings,
            new ToolStripSeparator(),
            _itemLockLayout,
            _itemResetLayout,
            new ToolStripSeparator(),
            _itemDnd,
            _itemToggleIcons,
            _itemRestoreShell,
            new ToolStripSeparator(),
            _itemStartup,
            _itemReset,
            new ToolStripSeparator(),
            _itemExit,
        });

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) onOpenPanel();
        };

        UpdateLanguage(initialLocale);
    }

    public void UpdateLanguage(string locale)
    {
        var s = Localization.GetTrayStrings(locale);
        _notifyIcon.Text = s.Tooltip.Length > 63 ? s.Tooltip[..63] : s.Tooltip;
        _itemOpenPanel.Text = s.OpenPanel;
        _itemOpenSettings.Text = s.OpenSettings;
        _itemDnd.Text = s.ToggleDnd;
        _itemLockLayout.Text = s.LockDesktopLayout;
        _itemResetLayout.Text = s.ResetDesktopLayout;
        _itemToggleIcons.Text = s.ToggleDesktopIcons;
        _itemRestoreShell.Text = s.RestoreNativeShell;
        _itemStartup.Text = s.LaunchAtStartup;
        _itemReset.Text = s.ResetAppearance;
        _itemExit.Text = s.Exit;
    }

    public void SetStartupChecked(bool enabled)
    {
        _itemStartup.Checked = enabled;
    }

    public void SetDesktopLockedChecked(bool locked)
    {
        _itemLockLayout.Checked = locked;
    }

    private static Icon CreateBrandedIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bgBrush = new LinearGradientBrush(
                new Rectangle(2, 6, 28, 20),
                Color.FromArgb(255, 16, 24, 39),
                Color.FromArgb(255, 0, 122, 255),
                45f);
            using var path = RoundedRect(new Rectangle(2, 7, 28, 18), 9);
            g.FillPath(bgBrush, path);
            using var dotBrush = new SolidBrush(Color.FromArgb(255, 248, 250, 252));
            g.FillEllipse(dotBrush, 8, 13, 6, 6);
            using var accentBrush = new SolidBrush(Color.FromArgb(255, 56, 189, 248));
            g.FillEllipse(accentBrush, 18, 13, 6, 6);
        }
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
