using System;
using System.IO;
using LuminaDesk;
using LuminaDesk.Services;
using Xunit;

namespace LuminaDesk.Tests;

public class CoreServicesTests
{
    [Fact]
    public void ToastXmlParser_ParsesHeaderBindingAndSubgroupLines()
    {
        var xml = """
            <toast activationType="Foreground" launch="chat:42">
              <header id="h1" title="WeChat" arguments="" />
              <visual>
                <binding template="ToastGeneric">
                  <text>Design Team</text>
                  <text>Alice: Updated deck</text>
                  <group>
                    <subgroup>
                      <text>Extra note</text>
                    </subgroup>
                  </group>
                </binding>
              </visual>
            </toast>
            """;

        var parsed = ToastXmlParser.Parse(xml);
        Assert.Equal("WeChat", parsed.HeaderTitle);
        Assert.Equal(new[] { "Design Team", "Alice: Updated deck", "Extra note" }, parsed.Lines);
        Assert.Equal("chat:42", parsed.LaunchArgs);
        Assert.Equal("Foreground", parsed.ActivationType);
    }

    [Fact]
    public void ToastXmlParser_HandlesMalformedXmlWithoutThrowing()
    {
        var parsed = ToastXmlParser.Parse("<toast><broken");
        Assert.Equal("", parsed.HeaderTitle);
        Assert.Empty(parsed.Lines);
    }

    [Fact]
    public void StartupManager_BuildFastLogonTaskXmlIgnoresDuplicateLogonsAndIsBatterySafe()
    {
        var xml = StartupManager.BuildFastLogonTaskXml(@"D:\Apps\LuminaDesk\LuminaDesk.exe", @"PC\User");
        Assert.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>", xml);
        Assert.Contains("<RestartOnFailure>", xml);
        Assert.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>", xml);
        Assert.Contains("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>", xml);
        Assert.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>", xml);
        Assert.Contains("<Priority>4</Priority>", xml);
        Assert.Contains(@"<Command>D:\Apps\LuminaDesk\LuminaDesk.exe</Command>", xml);
        Assert.Contains(@"<WorkingDirectory>D:\Apps\LuminaDesk</WorkingDirectory>", xml);
    }

    [Fact]
    public void ConfigStore_SavesAtomicallyAndRecoversFromCorruptJson()
    {
        var dir = Path.Combine(Path.GetTempPath(), "luminadesk-cfg-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "config.json");
            var store = new ConfigStore(path);

            Assert.Null(store.LoadOrNull());
            store.SaveAtomic("""{"version":2,"ui":{"language":"zh-CN"}}""");
            var loaded = store.LoadOrNull();
            Assert.NotNull(loaded);
            Assert.Equal("zh-CN", store.ReadLanguagePreference());

            File.WriteAllText(path, "{corrupt json!!!");
            Assert.Null(store.LoadOrNull());
            Assert.Equal("auto", store.ReadLanguagePreference());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Localization_ResolvesLocalesAndMaintainsFullParity()
    {
        Assert.Equal("zh-CN", Localization.ResolveLocale("auto", "zh-CN"));
        Assert.Equal("zh-CN", Localization.ResolveLocale("auto", "zh-HK"));
        Assert.Equal("en-US", Localization.ResolveLocale("auto", "ja-JP"));
        Assert.Equal("en-US", Localization.ResolveLocale("en-US", "zh-CN"));
        Assert.True(Localization.ValidateParity());

        var zh = Localization.GetTrayStrings("zh-CN");
        var en = Localization.GetTrayStrings("en-US");
        Assert.False(string.IsNullOrWhiteSpace(zh.OpenSettings));
        Assert.False(string.IsNullOrWhiteSpace(en.OpenSettings));
        Assert.NotEqual(zh.OpenSettings, en.OpenSettings);
    }

    [Fact]
    public void AssetExtractor_ExtractsAllEmbeddedSurfaceAssetsToHashedDir()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "luminadesk-assets-" + Guid.NewGuid().ToString("N"));
        try
        {
            var fakeAppBase = Path.Combine(tmp, "app");
            var cacheRoot = Path.Combine(tmp, "cache");
            Directory.CreateDirectory(fakeAppBase);

            var uiDir = AssetExtractor.EnsureUiDirectory(fakeAppBase, cacheRoot);
            foreach (var file in new[] { "index.html", "index.js", "desktop.html", "desktop.js", "dock.html", "dock.js", "settings.html", "settings.js" })
            {
                Assert.True(File.Exists(Path.Combine(uiDir, file)), $"Missing extracted asset {file}");
            }
            Assert.False(File.Exists(Path.Combine(uiDir, "topbar.html")));

            Assert.Equal(uiDir, AssetExtractor.EnsureUiDirectory(fakeAppBase, cacheRoot));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void ProcessFilter_IgnoresWindowsSystemBinariesAndKeepsUserDesktopApps()
    {
        Assert.True(ProcessFilter.IsIgnoredSystemProcess(@"C:\Windows\System32\svchost.exe"));
        Assert.True(ProcessFilter.IsIgnoredSystemProcess(@"C:\Windows\explorer.exe"));
        Assert.True(ProcessFilter.IsIgnoredSystemProcess(@"C:\Apps\LuminaDesk.exe"));
        Assert.True(ProcessFilter.IsIgnoredSystemProcess(@"C:\Program Files\App\crashpad_handler.exe"));
        Assert.False(ProcessFilter.IsIgnoredSystemProcess(@"C:\Apps\WeChat\Weixin.exe"));
        Assert.False(ProcessFilter.IsIgnoredSystemProcess(@"D:\Games\Steam\steam.exe"));
        Assert.Equal("weixin.exe", ProcessFilter.NormalizeExeKey(@"C:\Apps\WeChat\Weixin.exe"));
    }

    [Fact]
    public void DesktopFolderService_FiltersFolderShortcutsAndOemPromoStubs()
    {
        // Directory shortcuts must not pollute All Apps Launchpad
        Assert.True(DesktopFolderService.IsFilteredAppShortcut("Physics Notes", @"D:\Work\Physics", "", targetIsDirectory: true));
        // Lenovo cloud promo dynamic tiles must be excluded
        Assert.True(DesktopFolderService.IsFilteredAppShortcut(
            "PromoVideo",
            @"C:\Program Files (x86)\Lenovo\LeAppStore\LeASDyTile.exe",
            @"C:\ProgramData\Lenovo\LeAppStore\DyTRepo\4507_cloud.ico",
            targetIsDirectory: false));
        // Help/docs/uninstallers must be excluded
        Assert.True(DesktopFolderService.IsFilteredAppShortcut("App Help", @"C:\Apps\App\help.html", "", targetIsDirectory: false));
        Assert.True(DesktopFolderService.IsFilteredAppShortcut("Uninstall Tool", @"C:\Apps\App\uninst.exe", "", targetIsDirectory: false));
        // Genuine apps (including UWP/MSIX shortcuts with empty targetPath) must pass through
        Assert.False(DesktopFolderService.IsFilteredAppShortcut("ChatGPT", "", "", targetIsDirectory: false));
        Assert.False(DesktopFolderService.IsFilteredAppShortcut("Blender 5.3", @"D:\Apps\Blender\blender-launcher.exe", "", targetIsDirectory: false));
    }

    [Fact]
    public void IconExtractor_ParsesIconLocationAndExtractsSystemExecutableIcon()
    {
        Assert.Equal(@"C:\Apps\demo.ico", IconExtractor.ParseIconLocationPath("\"C:\\Apps\\demo.ico\",0"));
        Assert.Equal("", IconExtractor.ParseIconLocationPath(",0"));

        var notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        var uri = IconExtractor.ExtractDataUri(notepad);
        Assert.StartsWith("data:image/png;base64,", uri);
        Assert.True(uri.Length > 200);
    }

    [Fact]
    public void RunningAppsService_DistinguishesTrayWakeAppsFromHeadlessDaemons()
    {
        Assert.True(RunningAppsService.IsSingleInstanceTrayWakeExe("weixin.exe"));
        Assert.True(RunningAppsService.IsSingleInstanceTrayWakeExe("cloudmusic.exe"));
        Assert.False(RunningAppsService.IsSingleInstanceTrayWakeExe("antigravity.exe"));
        Assert.False(RunningAppsService.IsSingleInstanceTrayWakeExe("explorer.exe"));

        Assert.True(RunningAppsService.IsLikelyBackgroundDaemon(@"C:\Apps\app\crashpad_handler.exe"));
        Assert.True(RunningAppsService.IsLikelyBackgroundDaemon(@"C:\Apps\app\language_server_windows_x64.exe"));
        Assert.False(RunningAppsService.IsLikelyBackgroundDaemon(@"D:\Weixin\Weixin.exe"));
        Assert.False(RunningAppsService.IsLikelyBackgroundDaemon(@"D:\Apps\Blender\blender.exe"));
    }

    [Fact]
    public void RunningAppsService_IsSafeToTerminateProcessBlocksShellAndSystemBinaries()
    {
        Assert.False(RunningAppsService.IsSafeToTerminateProcess(@"C:\Windows\explorer.exe"));
        Assert.False(RunningAppsService.IsSafeToTerminateProcess(@"D:\Apps\LuminaDesk\LuminaDesk.exe"));
        Assert.False(RunningAppsService.IsSafeToTerminateProcess(@"C:\Windows\System32\svchost.exe"));
        Assert.False(RunningAppsService.IsSafeToTerminateProcess(@"C:\Windows\System32\dwm.exe"));
        Assert.False(RunningAppsService.IsSafeToTerminateProcess(""));
        Assert.True(RunningAppsService.IsSafeToTerminateProcess(@"D:\Weixin\Weixin.exe"));
        Assert.True(RunningAppsService.IsSafeToTerminateProcess(@"D:\Games\Steam\steam.exe"));
        Assert.True(RunningAppsService.IsSafeToTerminateProcess(@"D:\Apps\NetEase\cloudmusic.exe"));
    }

    [Fact]
    public void RunningAppsService_FiltersInternalTrayAndMessageWindowsLikeWeChatTrayMessage()
    {
        Assert.True(RunningAppsService.IsIgnoredHiddenHelperWindow("Qt51514WxTrayIconMessageWindowClass", "WxTrayIconMessageWindow"));
        Assert.True(RunningAppsService.IsIgnoredHiddenHelperWindow("Chrome_WidgetWin_0", ""));
        Assert.True(RunningAppsService.IsIgnoredHiddenHelperWindow("OleDdeWndClass", "DDE Server Window"));
        Assert.True(RunningAppsService.IsIgnoredHiddenHelperWindow("IME", "Default IME"));
        Assert.True(RunningAppsService.IsIgnoredHiddenHelperWindow("MSCTFIME UI", "MSCTFIME UI"));
        Assert.False(RunningAppsService.IsIgnoredHiddenHelperWindow("Qt51514QWindowIcon", "微信"));
        Assert.False(RunningAppsService.IsIgnoredHiddenHelperWindow("Chrome_WidgetWin_1", "QQ"));

        // Strictly accept real tray-hidden main windows while rejecting tray/helper shells
        Assert.True(RunningAppsService.IsRealHiddenMainWindow("Qt51514QWindowIcon", "微信", unchecked((int)0x96C70000), 0x00000100, 1250, 1073));
        Assert.True(RunningAppsService.IsRealHiddenMainWindow("Chrome_WidgetWin_1", "ChatGPT", 0x05070000, 0x00240100, 1707, 1067));
        Assert.False(RunningAppsService.IsRealHiddenMainWindow("Qt51514WxTrayIconMessageWindowClass", "WxTrayIconMessageWindow", 0x04C00000, 0x00000100, 1280, 779));
        Assert.False(RunningAppsService.IsRealHiddenMainWindow("Chrome_WidgetWin_0", "", 0x06CF0000, 0x00000100, 853, 513));
        Assert.False(RunningAppsService.IsRealHiddenMainWindow("OleDdeWndClass", "DDE Server Window", unchecked((int)0x84000000), 0, 0, 0));
    }

    [Fact]
    public void RunningAppsService_ResolvesSafeTrayWakeStrategyAndStaleWindowsAppsAumid()
    {
        Assert.Equal("protocol:steam://open/main", RunningAppsService.ResolveTrayWakeStrategy("steam.exe"));
        Assert.Equal("relaunch-single-instance", RunningAppsService.ResolveTrayWakeStrategy("cloudmusic.exe"));
        Assert.Equal("relaunch-single-instance", RunningAppsService.ResolveTrayWakeStrategy("哔哩哔哩.exe"));
        Assert.Equal("syscommand-restore", RunningAppsService.ResolveTrayWakeStrategy("weixin.exe"));
        Assert.Equal("syscommand-restore", RunningAppsService.ResolveTrayWakeStrategy("qq.exe"));

        Assert.Equal(
            "OpenAI.Codex_2p2nqsd0c76g0!App",
            RunningAppsService.TryDeriveWindowsAppsAumid(@"C:\Program Files\WindowsApps\OpenAI.Codex_26.1218.6710.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe"));
        Assert.Equal("", RunningAppsService.TryDeriveWindowsAppsAumid(@"D:\Weixin\Weixin.exe"));
    }

    [Fact]
    public void DockForm_SkipsRedundantGeometrySyncWhenBoundsAndPopoverStateUnchanged()
    {
        Assert.True(DockForm.ShouldSkipGeometrySync(
            lastLeft: 600, lastTop: 939, lastWidth: 500, lastHeight: 128, lastPopover: false,
            left: 600, top: 939, width: 500, height: 128, hasPopover: false));
        Assert.False(DockForm.ShouldSkipGeometrySync(
            lastLeft: 600, lastTop: 939, lastWidth: 500, lastHeight: 128, lastPopover: false,
            left: 580, top: 939, width: 540, height: 128, hasPopover: false));
        Assert.False(DockForm.ShouldSkipGeometrySync(
            lastLeft: 600, lastTop: 939, lastWidth: 500, lastHeight: 128, lastPopover: false,
            left: 600, top: 939, width: 500, height: 128, hasPopover: true));
    }

    [Fact]
    public void WinEventHookService_ClassifiesOsEventsAndShortCircuitsWhenSessionLocked()
    {
        // Non-interactive (locked screen) must short-circuit immediately to None
        Assert.Equal(WindowHookSignal.None, WinEventHookService.ClassifyWinEvent(0x0003, 0, isInteractive: false));
        // Non-window objects (child controls, caret, etc.) must be ignored
        Assert.Equal(WindowHookSignal.None, WinEventHookService.ClassifyWinEvent(0x8000, -8, isInteractive: true));
        // Foreground switch
        Assert.Equal(WindowHookSignal.ForegroundChanged, WinEventHookService.ClassifyWinEvent(0x0003, 0, isInteractive: true));
        // Window created / destroyed / shown / hidden / minimize transitions
        Assert.Equal(WindowHookSignal.WindowLifecycleChanged, WinEventHookService.ClassifyWinEvent(0x8000, 0, isInteractive: true));
        Assert.Equal(WindowHookSignal.WindowLifecycleChanged, WinEventHookService.ClassifyWinEvent(0x8001, 0, isInteractive: true));
        Assert.Equal(WindowHookSignal.WindowLifecycleChanged, WinEventHookService.ClassifyWinEvent(0x0016, 0, isInteractive: true));
        Assert.Equal(WindowHookSignal.WindowLifecycleChanged, WinEventHookService.ClassifyWinEvent(0x0017, 0, isInteractive: true));
        // Title change & move/resize end
        Assert.Equal(WindowHookSignal.TitleOrRectChanged, WinEventHookService.ClassifyWinEvent(0x800C, 0, isInteractive: true));
        Assert.Equal(WindowHookSignal.TitleOrRectChanged, WinEventHookService.ClassifyWinEvent(0x000B, 0, isInteractive: true));

        // Desktop shell foreground detection for 0ms Win+D reveal
        Assert.True(WinEventHookService.IsDesktopShellClass("Progman"));
        Assert.True(WinEventHookService.IsDesktopShellClass("WorkerW"));
        Assert.False(WinEventHookService.IsDesktopShellClass("Chrome_WidgetWin_1"));
    }

    [Fact]
    public void WebSurfaceForm_ReclaimsMemoryOnlyWhenReadyUnfocusedAndIdle()
    {
        Assert.True(WebSurfaceForm.ShouldReclaimWebViewMemory(webReady: true, isFocused: false, idleMs: 65_000, minIdleMs: 60_000));
        Assert.False(WebSurfaceForm.ShouldReclaimWebViewMemory(webReady: false, isFocused: false, idleMs: 90_000, minIdleMs: 60_000));
        Assert.False(WebSurfaceForm.ShouldReclaimWebViewMemory(webReady: true, isFocused: true, idleMs: 90_000, minIdleMs: 60_000));
        Assert.False(WebSurfaceForm.ShouldReclaimWebViewMemory(webReady: true, isFocused: false, idleMs: 10_000, minIdleMs: 60_000));

        // Keep desktop filmstrip textures hot in VRAM while session is active so Win+D never stutters;
        // only purge desktop canvas memory when the workstation is actually locked.
        Assert.False(WebSurfaceForm.ShouldReclaimDesktopCanvasMemory(sessionLocked: false, desktopOccluded: true));
        Assert.True(WebSurfaceForm.ShouldReclaimDesktopCanvasMemory(sessionLocked: true, desktopOccluded: true));
    }

    [Fact]
    public void RunningAppsService_FiltersDeletedTaskbarTabsAndComputesFocusLadderStrategy()
    {
        Assert.True(RunningAppsService.ShouldFilterWindowByShellState(isTaskbarTabDeleted: true, isHung: false));
        Assert.False(RunningAppsService.ShouldFilterWindowByShellState(isTaskbarTabDeleted: false, isHung: false));
        Assert.True(RunningAppsService.ShouldFilterWindowByShellState(isTaskbarTabDeleted: false, isHung: true));

        Assert.Equal(FocusStepResult.AlreadyFocused, RunningAppsService.SelectFocusOutcome(alreadyFg: true, directFg: false, switchFg: false, attachFg: false, altCtrlFg: false));
        Assert.Equal(FocusStepResult.DirectForeground, RunningAppsService.SelectFocusOutcome(alreadyFg: false, directFg: true, switchFg: false, attachFg: false, altCtrlFg: false));
        Assert.Equal(FocusStepResult.SwitchToWindow, RunningAppsService.SelectFocusOutcome(alreadyFg: false, directFg: false, switchFg: true, attachFg: false, altCtrlFg: false));
        Assert.Equal(FocusStepResult.AttachedThread, RunningAppsService.SelectFocusOutcome(alreadyFg: false, directFg: false, switchFg: false, attachFg: true, altCtrlFg: false));
        Assert.Equal(FocusStepResult.AltCtrlTap, RunningAppsService.SelectFocusOutcome(alreadyFg: false, directFg: false, switchFg: false, attachFg: false, altCtrlFg: true));
        Assert.Equal(FocusStepResult.Failed, RunningAppsService.SelectFocusOutcome(alreadyFg: false, directFg: false, switchFg: false, attachFg: false, altCtrlFg: false));
    }

    [Fact]
    public void WatchdogSupervisor_RestartsOnlyUnexpectedCrashesWithRateLimitAndBuildsElevatedXml()
    {
        // Clean exit (code 0) must NOT restart
        Assert.False(WatchdogSupervisor.ShouldRestartAfterExit(exitCode: 0, recentCrashTimestampsMs: Array.Empty<long>(), nowMs: 10_000, maxRapidRestarts: 3, windowMs: 60_000));
        // Unexpected crash within rate limit MUST restart
        Assert.True(WatchdogSupervisor.ShouldRestartAfterExit(exitCode: -1073741819, recentCrashTimestampsMs: new[] { 5_000L, 8_000L }, nowMs: 10_000, maxRapidRestarts: 3, windowMs: 60_000));
        // Crash loop (3 crashes within 60s) must stop restarting to protect user session
        Assert.False(WatchdogSupervisor.ShouldRestartAfterExit(exitCode: 1, recentCrashTimestampsMs: new[] { 2_000L, 5_000L, 8_000L }, nowMs: 10_000, maxRapidRestarts: 3, windowMs: 60_000));
        // Old crashes outside the 60s window do not block recovery
        Assert.True(WatchdogSupervisor.ShouldRestartAfterExit(exitCode: 1, recentCrashTimestampsMs: new[] { 1_000L, 2_000L, 3_000L }, nowMs: 90_000, maxRapidRestarts: 3, windowMs: 60_000));

        var elevXml = StartupManager.BuildFastLogonTaskXml(@"D:\Apps\LuminaDesk\LuminaDesk.exe", @"PC\User", elevated: true, useWatchdog: true);
        Assert.Contains("<RunLevel>HighestAvailable</RunLevel>", elevXml);
        Assert.Contains("<Priority>2</Priority>", elevXml);
        Assert.Contains("<Arguments>--watchdog</Arguments>", elevXml);
        Assert.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>", elevXml);
    }

    [Fact]
    public void DockForm_HitTestDockItemIndexResolvesPinnedAndRunningSlotsAccurately()
    {
        var bounds = new System.Drawing.Rectangle(600, 952, 600, 128);
        // 1 Start Orb + 2 pinned + 1 running extra at 1.0x DPI
        // Center = 900, pillW = 22 + 4*48 + 3*8 + 2*(5+8) = 264 -> pillLeft = 768, contentStart = 779
        // Start Orb: [779..827], div: [835..848], item 0: [848..896], item 1: [904..952], div: [960..973], item 2: [973..1021]
        Assert.Equal(-1, DockForm.HitTestDockItemIndex(800, 1040, bounds, 1.0f, true, 2, 3));
        Assert.Equal(0, DockForm.HitTestDockItemIndex(870, 1040, bounds, 1.0f, true, 2, 3));
        Assert.Equal(1, DockForm.HitTestDockItemIndex(928, 1040, bounds, 1.0f, true, 2, 3));
        Assert.Equal(2, DockForm.HitTestDockItemIndex(995, 1040, bounds, 1.0f, true, 2, 3));
        Assert.Equal(-1, DockForm.HitTestDockItemIndex(870, 960, bounds, 1.0f, true, 2, 3)); // Above pill
    }

    [Fact]
    public void DesktopFolderService_CreatesValidFolderOfficeAndTextFilesWithDeduplication()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "luminadesk-create-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var svc = new DesktopFolderService();

            var f1 = svc.CreateDesktopItem(tmp, "folder", "学习资料");
            Assert.True(f1.Success);
            Assert.True(Directory.Exists(f1.FullPath));

            var f2 = svc.CreateDesktopItem(tmp, "folder", "学习资料");
            Assert.True(f2.Success);
            Assert.Equal("学习资料 (2)", f2.Name);
            Assert.True(Directory.Exists(f2.FullPath));

            foreach (var kind in new[] { "docx", "xlsx", "pptx" })
            {
                var res = svc.CreateDesktopItem(tmp, kind, "测试文档");
                Assert.True(res.Success);
                Assert.True(File.Exists(res.FullPath));
                Assert.EndsWith("." + kind, res.Name);
                using var zip = System.IO.Compression.ZipFile.OpenRead(res.FullPath);
                Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
            }

            var txt = svc.CreateDesktopItem(tmp, "txt", "备忘录");
            Assert.True(txt.Success);
            Assert.Equal("备忘录.txt", txt.Name);
            Assert.True(File.Exists(txt.FullPath));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void ConfigStore_DefaultsDesktopTemplateToClassicAndPreservesChronoTemplates()
    {
        var dir = Path.Combine(Path.GetTempPath(), "luminadesk-tpl-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "config.json");
            var store = new ConfigStore(path);

            var fresh = store.LoadOrCreateDefault("zh-CN");
            Assert.Equal("classic", fresh["desktop"]?["template"]?.GetValue<string>());
            Assert.Equal("natural", fresh["desktop"]?["filmstrip"]?["fitMode"]?.GetValue<string>());
            Assert.False(fresh["desktop"]?["filmstrip"]?["reverse"]?.GetValue<bool>() ?? true);

            // Legacy config missing template / fitMode / reverse upgrades cleanly to classic defaults
            store.SaveAtomic("""{"version":2,"desktop":{"showClock":true,"filmstrip":{"enabled":false,"photos":[]}}}""");
            var upgraded = store.LoadOrCreateDefault("en-US");
            Assert.Equal("classic", upgraded["desktop"]?["template"]?.GetValue<string>());
            Assert.Equal("natural", upgraded["desktop"]?["filmstrip"]?["fitMode"]?.GetValue<string>());
            Assert.False(upgraded["desktop"]?["filmstrip"]?["reverse"]?.GetValue<bool>() ?? true);

            // Chrono-Atelier selection survives persistence round-trip
            store.SaveAtomic("""{"version":2,"desktop":{"template":"chrono-obsidian","filmstrip":{"fitMode":"portrait","reverse":true,"photos":[]}}}""");
            var chrono = store.LoadOrCreateDefault("zh-CN");
            Assert.Equal("chrono-obsidian", chrono["desktop"]?["template"]?.GetValue<string>());
            Assert.Equal("portrait", chrono["desktop"]?["filmstrip"]?["fitMode"]?.GetValue<string>());
            Assert.True(chrono["desktop"]?["filmstrip"]?["reverse"]?.GetValue<bool>() ?? false);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
