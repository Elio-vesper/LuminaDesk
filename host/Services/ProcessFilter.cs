namespace LuminaDesk.Services;

public static class ProcessFilter
{
    private static readonly HashSet<string> IgnoredExeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe",
        "svchost.exe",
        "conhost.exe",
        "cmd.exe",
        "powershell.exe",
        "pwsh.exe",
        "dwm.exe",
        "csrss.exe",
        "wininit.exe",
        "winlogon.exe",
        "services.exe",
        "lsass.exe",
        "sihost.exe",
        "taskhostw.exe",
        "runtimebroker.exe",
        "searchhost.exe",
        "searchindexer.exe",
        "startmenuexperiencehost.exe",
        "shellexperiencehost.exe",
        "textinputhost.exe",
        "ctfmon.exe",
        "applicationframehost.exe",
        "systemsettings.exe",
        "securityhealthsystray.exe",
        "securityhealthservice.exe",
        "phoneexperiencehost.exe",
        "nvdisplay.container.exe",
        "nvcontainer.exe",
        "igfxem.exe",
        "rtkauduservice64.exe",
        "ravbg64.exe",
        "msedgewebview2.exe",
        "crashpad_handler.exe",
        "crashreporter.exe",
        "seelen-ui.exe",
        "seelen_ui.exe",
        "luminadesk.exe",
        "windynamicisland.exe",
        "fontdrvhost.exe",
        "dllhost.exe",
        "wmiprvse.exe",
        "spoolsv.exe",
        "audiodg.exe",
        "widgetservice.exe",
        "widgets.exe",
        "lockapp.exe",
        "smartscreen.exe",
        "backgroundtaskhost.exe",
        "compattelrunner.exe",
        "musnotification.exe",
    };

    public static string NormalizeExeKey(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return "";
        return Path.GetFileName(exePath.Trim()).ToLowerInvariant();
    }

    public static bool IsIgnoredSystemProcess(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return true;
        var clean = exePath.Trim();
        var fileName = Path.GetFileName(clean);
        if (string.IsNullOrEmpty(fileName)) return true;
        if (IgnoredExeNames.Contains(fileName)) return true;

        var lower = clean.ToLowerInvariant();
        if (lower.Contains(@"\windows\system32\") ||
            lower.Contains(@"\windows\syswow64\") ||
            lower.Contains(@"\windows\systemapps\") ||
            lower.Contains(@"\windows\immersivecontrolpanel\"))
        {
            return true;
        }

        if (fileName.Contains("crashpad", StringComparison.OrdinalIgnoreCase) ||
            fileName.Contains("helper", StringComparison.OrdinalIgnoreCase) ||
            fileName.Contains("updater", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith("service.exe", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }
}
