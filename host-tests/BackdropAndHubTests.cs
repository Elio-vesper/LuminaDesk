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
}
