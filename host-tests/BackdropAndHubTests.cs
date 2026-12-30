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
}
