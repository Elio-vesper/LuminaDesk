namespace LuminaDesk;

public sealed record TrayStrings(
    string Tooltip,
    string OpenPanel,
    string OpenSettings,
    string ToggleDnd,
    string LockDesktopLayout,
    string ResetDesktopLayout,
    string ToggleDesktopIcons,
    string RestoreNativeShell,
    string LaunchAtStartup,
    string ResetAppearance,
    string Exit);

public static class Localization
{
    private static readonly Dictionary<string, TrayStrings> Dictionaries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zh-CN"] = new TrayStrings(
            Tooltip: "LuminaDesk 灵动岛与模块化桌面",
            OpenPanel: "打开灵动岛面板",
            OpenSettings: "外观与模块设置",
            ToggleDnd: "切换免打扰",
            LockDesktopLayout: "固定桌面模块位置",
            ResetDesktopLayout: "复原桌面默认位置",
            ToggleDesktopIcons: "显示/隐藏原生桌面图标",
            RestoreNativeShell: "恢复原生任务栏与图标",
            LaunchAtStartup: "开机自动启动",
            ResetAppearance: "重置外观与尺寸",
            Exit: "退出 LuminaDesk"),
        ["en-US"] = new TrayStrings(
            Tooltip: "LuminaDesk Dynamic Island & Modular Desktop",
            OpenPanel: "Open Dynamic Island",
            OpenSettings: "Appearance & Modules",
            ToggleDnd: "Toggle Do Not Disturb",
            LockDesktopLayout: "Lock Desktop Positions",
            ResetDesktopLayout: "Restore Default Layout",
            ToggleDesktopIcons: "Toggle Native Desktop Icons",
            RestoreNativeShell: "Restore Native Taskbar & Icons",
            LaunchAtStartup: "Launch at Startup",
            ResetAppearance: "Reset Style & Size",
            Exit: "Quit LuminaDesk"),
    };

    public static string ResolveLocale(string? pref, string? osLocale)
    {
        if (string.Equals(pref, "zh-CN", StringComparison.OrdinalIgnoreCase)) return "zh-CN";
        if (string.Equals(pref, "en-US", StringComparison.OrdinalIgnoreCase)) return "en-US";
        var os = (osLocale ?? string.Empty).Trim();
        return os.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en-US";
    }

    public static TrayStrings GetTrayStrings(string? locale)
    {
        if (!string.IsNullOrEmpty(locale) && Dictionaries.TryGetValue(locale, out var strings))
        {
            return strings;
        }
        return Dictionaries["en-US"];
    }

    public static bool ValidateParity()
    {
        if (!Dictionaries.TryGetValue("zh-CN", out var zh) || !Dictionaries.TryGetValue("en-US", out var en))
        {
            return false;
        }
        foreach (var prop in typeof(TrayStrings).GetProperties())
        {
            var zv = prop.GetValue(zh) as string;
            var ev = prop.GetValue(en) as string;
            if (string.IsNullOrWhiteSpace(zv) || string.IsNullOrWhiteSpace(ev)) return false;
        }
        return true;
    }
}
