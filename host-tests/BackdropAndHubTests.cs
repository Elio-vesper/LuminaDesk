using System;
using System.IO;
using LuminaDesk;
using LuminaDesk.Services;
using Xunit;

namespace LuminaDesk.Tests;

public class BackdropAndHubTests
{
    [Fact]
    public void BackdropController_DegradesAcrylicToTransparentWhenOsTransparencyDisabled()
    {
        Assert.Equal("acrylic", BackdropController.ResolveEffectiveMode("acrylic", transparencyEnabled: true));
        Assert.Equal("transparent", BackdropController.ResolveEffectiveMode("acrylic", transparencyEnabled: false));
        Assert.Equal("transparent", BackdropController.ResolveEffectiveMode("transparent", transparencyEnabled: true));
    }

    [Fact]
    public void DesktopFolderService_ListsFoldersFirst_HidesDesktopIni_AndLeavesArchivesForBlueSvg()
    {
        var dir = Path.Combine(Path.GetTempPath(), "luminadesk-folder-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(dir, "Courses"));
            File.WriteAllText(Path.Combine(dir, "desktop.ini"), "[.ShellClassInfo]");
            File.WriteAllText(Path.Combine(dir, "archive.zip"), "PK");
            File.WriteAllText(Path.Combine(dir, "notes.md"), "# Notes");

            var svc = new DesktopFolderService();
            var entries = svc.ListFolder(dir, 50);

            Assert.Equal(3, entries.Count);
            Assert.Equal("Courses", entries[0].Name);
            Assert.True(entries[0].IsDirectory);
            Assert.DoesNotContain(entries, e => e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));
            var zip = Assert.Single(entries, e => e.Name == "archive.zip");
            Assert.Equal("", zip.IconDataUri); // Rendered by crisp macOS Blue Zipper SVG in UI
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void DesktopFolderService_OpenPathRejectsDangerousSchemesAndNonExistentPaths()
    {
        var svc = new DesktopFolderService();
        Assert.False(svc.OpenPath("ms-msdt:/id PCWDiagnostic"));
        Assert.False(svc.OpenPath("cmd.exe /c calc"));
        Assert.False(svc.OpenPath(@"C:\NonExistent\FakeFile_12345.exe"));
    }

    [Fact]
    public void RunningAppsService_SanitizesProtocolUrlsAndAppUmids()
    {
        Assert.True(RunningAppsService.IsSafeHttpUrl("https://github.com/Elio-vesper/LuminaDesk"));
        Assert.False(RunningAppsService.IsSafeHttpUrl("ms-msdt://evil"));
        Assert.False(RunningAppsService.IsSafeHttpUrl("file:///C:/Windows/System32/cmd.exe"));
        Assert.True(RunningAppsService.IsSafeAppUmid("Microsoft.YourPhone_8wekyb3d8bbwe!App"));
        Assert.True(RunningAppsService.IsSafeAppUmid("electron.app.Antigravity"));
        Assert.False(RunningAppsService.IsSafeAppUmid("bad\" /c calc"));
        Assert.False(RunningAppsService.IsSafeAppUmid("has space!App"));
    }

    [Fact]
    public void DesktopCanvasForm_ZOrderPlacement_NoOpWhenAlreadyDirectlyAboveDesktopShell()
    {
        var self = new IntPtr(0x280CDC);
        var progman = new IntPtr(0x101CA);

        var placement = DesktopCanvasForm.ResolveDesktopZOrderPlacement(
            selfHandle: self,
            desktopShell: progman,
            getPrevWindow: h => h == progman ? self : IntPtr.Zero,
            isTopMostWindow: _ => false);

        Assert.False(placement.NeedsMove);
    }

    [Fact]
    public void DesktopCanvasForm_ZOrderPlacement_InsertsBehindAppWindowWhenNormalAppsOpen()
    {
        var self = new IntPtr(0x280CDC);
        var progman = new IntPtr(0x101CA);
        var helperAboveProgman = new IntPtr(0x50AA6);

        // Even if self floated above Antigravity, anchoring after helperAboveProgman pulls it behind all apps
        var placement = DesktopCanvasForm.ResolveDesktopZOrderPlacement(
            selfHandle: self,
            desktopShell: progman,
            getPrevWindow: h => h == progman ? helperAboveProgman : IntPtr.Zero,
            isTopMostWindow: _ => false);

        Assert.True(placement.NeedsMove);
        Assert.Equal(helperAboveProgman, placement.InsertAfter);
    }

    [Fact]
    public void DesktopCanvasForm_ZOrderPlacement_RaisesAboveProgmanUnderTopMostOnWinD()
    {
        var self = new IntPtr(0x280CDC);
        var progman = new IntPtr(0x101CA);
        var islandTopMost = new IntPtr(0x80DB8);

        // On Win+D, Progman is raised right beneath TopMost overlays (Island/TopBar/Dock)
        var placement = DesktopCanvasForm.ResolveDesktopZOrderPlacement(
            selfHandle: self,
            desktopShell: progman,
            getPrevWindow: h => h == progman ? islandTopMost : IntPtr.Zero,
            isTopMostWindow: h => h == islandTopMost);

        Assert.True(placement.NeedsMove);
        Assert.Equal(IntPtr.Zero, placement.InsertAfter); // HWND_TOP places non-topmost window right below TopMost, above Progman
    }

    [Fact]
    public void DesktopCanvasForm_ZOrderPlacement_FallsBackToBottomWhenDesktopShellMissing()
    {
        var placement = DesktopCanvasForm.ResolveDesktopZOrderPlacement(
            selfHandle: new IntPtr(0x280CDC),
            desktopShell: IntPtr.Zero,
            getPrevWindow: _ => IntPtr.Zero,
            isTopMostWindow: _ => false);

        Assert.True(placement.NeedsMove);
        Assert.Equal(new IntPtr(1), placement.InsertAfter); // HWND_BOTTOM
    }

    [Fact]
    public void ShellVisibilityService_RehidesTaskbarAfterWinDUnlessStartMenuIsOpen()
    {
        Assert.True(ShellVisibilityService.ShouldRehideTaskbar(weHidTaskbar: true, taskbarVisible: true, foregroundClass: "Chrome_WidgetWin_1"));
        Assert.True(ShellVisibilityService.ShouldRehideTaskbar(weHidTaskbar: true, taskbarVisible: true, foregroundClass: "Progman"));
        Assert.False(ShellVisibilityService.ShouldRehideTaskbar(weHidTaskbar: true, taskbarVisible: false, foregroundClass: "Chrome_WidgetWin_1"));
        Assert.False(ShellVisibilityService.ShouldRehideTaskbar(weHidTaskbar: false, taskbarVisible: true, foregroundClass: "Chrome_WidgetWin_1"));
        Assert.False(ShellVisibilityService.ShouldRehideTaskbar(weHidTaskbar: true, taskbarVisible: true, foregroundClass: "Windows.UI.Core.CoreWindow"));

        Assert.True(ShellVisibilityService.ShouldRehideDesktopIcons(wantHidden: true, iconsCurrentlyVisible: true));
        Assert.False(ShellVisibilityService.ShouldRehideDesktopIcons(wantHidden: true, iconsCurrentlyVisible: false));
        Assert.False(ShellVisibilityService.ShouldRehideDesktopIcons(wantHidden: false, iconsCurrentlyVisible: true));
    }

    [Fact]
    public void FullscreenMonitorService_DoesNotTreatMaximizedFramelessAppsAsFullscreenGames()
    {
        Assert.False(FullscreenMonitorService.IsBorderlessFullscreenRect(coversPrimary: true, hasStandardCaption: false, isMaximized: true));
        Assert.False(FullscreenMonitorService.IsBorderlessFullscreenRect(coversPrimary: true, hasStandardCaption: true, isMaximized: false));
        Assert.True(FullscreenMonitorService.IsBorderlessFullscreenRect(coversPrimary: true, hasStandardCaption: false, isMaximized: false));
    }

    [Fact]
    public void MediaSessionService_ParsesCloudMusicWindowTitlesAndIgnoresIdlePlaceholders()
    {
        var (title, artist) = MediaSessionService.ParseWindowTrackTitle("BUBBLE-cho. - SUGINAMI JUNIOR CHORUS");
        Assert.Equal("BUBBLE-cho.", title);
        Assert.Equal("SUGINAMI JUNIOR CHORUS", artist);

        var (emptyTitle, emptyArtist) = MediaSessionService.ParseWindowTrackTitle("网易云音乐");
        Assert.Equal("", emptyTitle);
        Assert.Equal("", emptyArtist);
    }

    [Fact]
    public void DesktopShellAttachment_RaisedDesktopWin11_EmbedsLayeredChildInProgmanAboveDefViewWhenIconsHidden()
    {
        var progman = new IntPtr(0x101CA);
        var defView = new IntPtr(0x101CE);
        var childWorkerW = new IntPtr(0x2014C);
        var topology = new DesktopShellTopology(
            Progman: progman,
            IsRaisedDesktop: true,
            ShellDefView: defView,
            ShellDefViewHost: progman,
            BackgroundWorkerW: childWorkerW);

        var plan = DesktopShellAttachment.ResolveAttachmentPlan(topology, hideNativeDesktopIcons: true);

        Assert.Equal(DesktopShellAttachMode.ProgmanRaisedDesktop, plan.Mode);
        Assert.Equal(progman, plan.ParentHandle);
        Assert.Equal(IntPtr.Zero, plan.InsertAfter); // HWND_TOP above SHELLDLL_DefView & WorkerW for direct interaction
        Assert.True(plan.RequiresLayeredChild);
        Assert.False(plan.NeedsSpawnWorkerW); // Existing WorkerW must NOT receive 0x052C
        Assert.True(plan.EnsureWorkerWAtBottom);
    }

    [Fact]
    public void DesktopShellAttachment_RaisedDesktopWin11_PlacesBelowDefViewWhenNativeIconsShown()
    {
        var progman = new IntPtr(0x101CA);
        var defView = new IntPtr(0x101CE);
        var childWorkerW = new IntPtr(0x2014C);
        var topology = new DesktopShellTopology(
            Progman: progman,
            IsRaisedDesktop: true,
            ShellDefView: defView,
            ShellDefViewHost: progman,
            BackgroundWorkerW: childWorkerW);

        var plan = DesktopShellAttachment.ResolveAttachmentPlan(topology, hideNativeDesktopIcons: false);

        Assert.Equal(DesktopShellAttachMode.ProgmanRaisedDesktop, plan.Mode);
        Assert.Equal(progman, plan.ParentHandle);
        Assert.Equal(defView, plan.InsertAfter); // Below SHELLDLL_DefView so native icons stay visible & clickable
        Assert.True(plan.RequiresLayeredChild);
        Assert.False(plan.NeedsSpawnWorkerW);
        Assert.True(plan.EnsureWorkerWAtBottom);
    }

    [Fact]
    public void DesktopShellAttachment_LegacyDesktop_EmbedsInShellHostOrBackgroundWorkerW()
    {
        var progman = new IntPtr(0x100EC);
        var defView = new IntPtr(0x100EE);
        var defViewHost = new IntPtr(0x10190);
        var bgWorkerW = new IntPtr(0x100B8A);

        var topologyWithWorker = new DesktopShellTopology(
            Progman: progman,
            IsRaisedDesktop: false,
            ShellDefView: defView,
            ShellDefViewHost: defViewHost,
            BackgroundWorkerW: bgWorkerW);

        // Icons hidden: attach to DefView host at HWND_TOP so interactive widgets receive clicks directly
        var hiddenPlan = DesktopShellAttachment.ResolveAttachmentPlan(topologyWithWorker, hideNativeDesktopIcons: true);
        Assert.Equal(DesktopShellAttachMode.LegacyShellHost, hiddenPlan.Mode);
        Assert.Equal(defViewHost, hiddenPlan.ParentHandle);
        Assert.Equal(IntPtr.Zero, hiddenPlan.InsertAfter);
        Assert.False(hiddenPlan.RequiresLayeredChild);
        Assert.False(hiddenPlan.NeedsSpawnWorkerW);

        // Icons shown: attach to background WorkerW behind SHELLDLL_DefView
        var shownPlan = DesktopShellAttachment.ResolveAttachmentPlan(topologyWithWorker, hideNativeDesktopIcons: false);
        Assert.Equal(DesktopShellAttachMode.LegacyBackgroundWorkerW, shownPlan.Mode);
        Assert.Equal(bgWorkerW, shownPlan.ParentHandle);
        Assert.False(shownPlan.NeedsSpawnWorkerW);

        // Missing background WorkerW on legacy desktop requests 0x052C spawn ONLY when absent
        var missingWorkerTopology = topologyWithWorker with { BackgroundWorkerW = IntPtr.Zero };
        var spawnPlan = DesktopShellAttachment.ResolveAttachmentPlan(missingWorkerTopology, hideNativeDesktopIcons: false);
        Assert.True(spawnPlan.NeedsSpawnWorkerW);
    }

    [Fact]
    public void DesktopShellAttachment_FallbackWhenProgmanMissing_AndComputesMultiMonitorRelativeRect()
    {
        var missing = new DesktopShellTopology(IntPtr.Zero, false, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        var fallback = DesktopShellAttachment.ResolveAttachmentPlan(missing, hideNativeDesktopIcons: true);
        Assert.Equal(DesktopShellAttachMode.TopLevelFallback, fallback.Mode);
        Assert.Equal(IntPtr.Zero, fallback.ParentHandle);

        // Single monitor: Progman at (0,0), Primary at (0,0,1707,1067) -> (0,0,1707,1067)
        var single = DesktopShellAttachment.ComputeRelativeBounds(
            new System.Drawing.Rectangle(0, 0, 1707, 1067),
            new System.Drawing.Rectangle(0, 0, 1707, 1067));
        Assert.Equal(new System.Drawing.Rectangle(0, 0, 1707, 1067), single);

        // Multi-monitor with secondary screen on the left (-1920..0): Progman left is -1920, Primary left is 0 -> relX = +1920
        var multi = DesktopShellAttachment.ComputeRelativeBounds(
            new System.Drawing.Rectangle(0, 0, 2560, 1440),
            new System.Drawing.Rectangle(-1920, 0, 4480, 1440));
        Assert.Equal(new System.Drawing.Rectangle(1920, 0, 2560, 1440), multi);
    }

    [Fact]
    public void DesktopShellAttachment_WebView2ArgsDisableOcclusionEvictionAndEnableGpuFastPath()
    {
        var args = DesktopShellAttachment.BuildWebView2BrowserArguments();
        Assert.Contains("CalculateNativeWinOcclusion", args);
        Assert.Contains("PaintHolding", args);
        Assert.Contains("--disable-backgrounding-occluded-windows", args);
        Assert.Contains("--disable-background-timer-throttling", args);
        Assert.Contains("--enable-gpu-rasterization", args);
        Assert.Contains("--use-angle=d3d11", args);

        // Explorer restart re-attachment check
        var prog1 = new IntPtr(0x101CA);
        var prog2 = new IntPtr(0x20200);
        Assert.False(DesktopShellAttachment.ShouldReattachAfterShellEvent(prog1, prog1, prog1, attachedParentAlive: true));
        Assert.True(DesktopShellAttachment.ShouldReattachAfterShellEvent(IntPtr.Zero, prog1, prog1, attachedParentAlive: true));
        Assert.True(DesktopShellAttachment.ShouldReattachAfterShellEvent(prog1, prog1, prog2, attachedParentAlive: true));
        Assert.True(DesktopShellAttachment.ShouldReattachAfterShellEvent(prog1, prog1, prog1, attachedParentAlive: false));
        // On legacy pre-24H2 WorkerW attachment, attachedParent != liveProgman is normal when WorkerW is alive
        var workerW = new IntPtr(0x100B8A);
        Assert.False(DesktopShellAttachment.ShouldReattachAfterShellEvent(
            workerW, workerW, prog1, attachedParentAlive: true, DesktopShellAttachMode.LegacyBackgroundWorkerW));
    }

    [Fact]
    public void WinEventHookService_CoalescesWindowListRefreshLongerImmediatelyAfterDesktopReveal()
    {
        Assert.Equal(480, WinEventHookService.ResolveWindowListDebounceMs(msSinceDesktopReveal: 50, baseDelayMs: 240));
        Assert.Equal(480, WinEventHookService.ResolveWindowListDebounceMs(msSinceDesktopReveal: 350, baseDelayMs: 240));
        Assert.Equal(240, WinEventHookService.ResolveWindowListDebounceMs(msSinceDesktopReveal: 900, baseDelayMs: 240));
        Assert.Equal(550, WinEventHookService.ResolveWindowListDebounceMs(msSinceDesktopReveal: 100, baseDelayMs: 550));
    }

    [Fact]
    public void FullscreenMonitorService_DetectsDesktopOcclusionEvenWhenSmallWindowIsFocusedAboveMaximizedApp()
    {
        var screen = new System.Drawing.Rectangle(0, 0, 1707, 1067);
        // QQ (small 49% window) focused on top of maximized Antigravity -> desktop IS occluded!
        var candidates = new[]
        {
            (Rect: new System.Drawing.Rectangle(400, 10, 858, 1038), IsZoomed: false),
            (Rect: new System.Drawing.Rectangle(-7, -7, 1721, 1081), IsZoomed: true),
        };
        Assert.True(FullscreenMonitorService.IsScreenOccludedByAnyWindow(screen, candidates));

        // Only a small half-screen QQ window on desktop -> desktop is NOT occluded
        var smallOnly = new[]
        {
            (Rect: new System.Drawing.Rectangle(400, 10, 858, 1038), IsZoomed: false),
        };
        Assert.False(FullscreenMonitorService.IsScreenOccludedByAnyWindow(screen, smallOnly));

        // Large non-maximized window covering >= 75% of screen -> desktop IS occluded
        var largeWin = new[]
        {
            (Rect: new System.Drawing.Rectangle(40, 20, 1600, 960), IsZoomed: false),
        };
        Assert.True(FullscreenMonitorService.IsScreenOccludedByAnyWindow(screen, largeWin));
    }

    [Fact]
    public void RunningAppsService_WakesTrayHiddenChatGptViaAumid_SkipsProgmanAttach_AndDetectsAppTargets()
    {
        Assert.Equal("aumid", RunningAppsService.ResolveTrayWakeStrategy("chatgpt.exe"));
        Assert.True(RunningAppsService.ShouldSkipAttachThreadInput("Progman"));
        Assert.True(RunningAppsService.ShouldSkipAttachThreadInput("WorkerW"));
        Assert.False(RunningAppsService.ShouldSkipAttachThreadInput("Chrome_WidgetWin_1"));

        Assert.True(RunningAppsService.IsAppLaunchTarget(@"C:\Users\Public\Desktop\微信.lnk"));
        Assert.True(RunningAppsService.IsAppLaunchTarget(@"D:\Weixin\Weixin.exe"));
        Assert.False(RunningAppsService.IsAppLaunchTarget(@"C:\Users\Demo\Desktop\Report.docx"));
        Assert.False(RunningAppsService.IsAppLaunchTarget(@"C:\Users\Demo\Desktop\Folder"));
    }

    [Fact]
    public void StateHub_BuildsDeterministicDockItemsSignatureForRedundantPushSkipping()
    {
        var listA = new[]
        {
            new DockItemDto("WeChat", @"D:\Weixin\Weixin.exe", "weixin.exe", "data:image/png;base64,AAA", true, true, 1234),
            new DockItemDto("QQ", @"D:\QQ\QQ.exe", "qq.exe", "data:image/png;base64,BBB", true, false, null),
        };
        var listSame = new[]
        {
            new DockItemDto("WeChat", @"D:\Weixin\Weixin.exe", "weixin.exe", "data:image/png;base64,AAA", true, true, 1234),
            new DockItemDto("QQ", @"D:\QQ\QQ.exe", "qq.exe", "data:image/png;base64,BBB", true, false, null),
        };
        var listChanged = new[]
        {
            new DockItemDto("WeChat", @"D:\Weixin\Weixin.exe", "weixin.exe", "data:image/png;base64,AAA", true, true, 1234),
            new DockItemDto("QQ", @"D:\QQ\QQ.exe", "qq.exe", "data:image/png;base64,BBB", true, true, 5678),
        };

        Assert.Equal(StateHub.BuildDockItemsSignature(listA), StateHub.BuildDockItemsSignature(listSame));
        Assert.NotEqual(StateHub.BuildDockItemsSignature(listA), StateHub.BuildDockItemsSignature(listChanged));
    }

    [Fact]
    public void StateHub_ResolveDesktopBackdropState_UsesOpaqueTitaniumForChronoTemplatesAndKeepsClassicBehavior()
    {
        var obs = StateHub.ResolveDesktopBackdropState("chrono-obsidian", filmEnabled: false, hasPhotos: false, atmosphere: "default");
        Assert.True(obs.Opaque);
        Assert.Equal(System.Drawing.Color.FromArgb(255, 14, 17, 23), obs.SolidBg);

        var silver = StateHub.ResolveDesktopBackdropState("chrono-silver", filmEnabled: false, hasPhotos: false, atmosphere: "default");
        Assert.True(silver.Opaque);
        Assert.Equal(System.Drawing.Color.FromArgb(255, 230, 232, 228), silver.SolidBg);

        var classicTransparent = StateHub.ResolveDesktopBackdropState("classic", filmEnabled: false, hasPhotos: false, atmosphere: "default");
        Assert.False(classicTransparent.Opaque);
        Assert.Null(classicTransparent.SolidBg);

        var classicSky = StateHub.ResolveDesktopBackdropState("classic", filmEnabled: true, hasPhotos: true, atmosphere: "sky-azure");
        Assert.True(classicSky.Opaque);
        Assert.Equal(System.Drawing.Color.FromArgb(255, 139, 208, 255), classicSky.SolidBg);
    }
}
