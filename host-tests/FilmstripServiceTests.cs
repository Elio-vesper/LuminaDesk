using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.Json.Nodes;
using LuminaDesk;
using LuminaDesk.Services;
using Xunit;

namespace LuminaDesk.Tests;

public class FilmstripServiceTests
{
    [Fact]
    public void ImportImageFiles_TrimsLetterboxDeduplicatesAndResizes()
    {
        var tmpRoot = Path.Combine(Path.GetTempPath(), "lumina-film-test-" + Guid.NewGuid().ToString("N"));
        var framesDir = Path.Combine(tmpRoot, "frames");
        var srcDir = Path.Combine(tmpRoot, "src");
        Directory.CreateDirectory(srcDir);

        try
        {
            var imgPath = Path.Combine(srcDir, "sample.jpg");
            using (var bmp = new Bitmap(1200, 800))
            {
                using var g = Graphics.FromImage(bmp);
                g.Clear(Color.Black);
                using var brush = new SolidBrush(Color.FromArgb(220, 150, 170));
                g.FillRectangle(brush, 0, 80, 1200, 640); // 80px black bars top & bottom
                bmp.Save(imgPath, ImageFormat.Jpeg);
            }

            using var svc = new FilmstripService(framesDir);
            var imported = svc.ImportImageFiles(new[] { imgPath });
            Assert.Single(imported);
            var outFile = Path.Combine(framesDir, imported[0].FileName);
            Assert.True(File.Exists(outFile));

            using (var resultBmp = new Bitmap(outFile))
            {
                Assert.True(Math.Max(resultBmp.Width, resultBmp.Height) <= 960);
                // Top/bottom black bars should have been trimmed so aspect ratio is wider than 1200/800 (1.5)
                Assert.True((double)resultBmp.Width / resultBmp.Height > 1.65);
            }

            // Merging twice deduplicates cleanly
            var cfg = new JsonObject();
            Assert.Equal(1, FilmstripService.MergePhotosIntoConfig(cfg, imported));
            Assert.Equal(0, FilmstripService.MergePhotosIntoConfig(cfg, imported));
            Assert.Single((JsonArray)cfg["desktop"]!["filmstrip"]!["photos"]!);

            // Path traversal delete must be rejected
            Assert.False(svc.DeleteFrameFile(@"..\evil.jpg"));
            Assert.True(svc.DeleteFrameFile(imported[0].FileName));
            Assert.False(File.Exists(outFile));
        }
        finally
        {
            if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true);
        }
    }

    [Fact]
    public void ScanFolderImages_ImportsOnlySupportedImageExtensions()
    {
        var tmpRoot = Path.Combine(Path.GetTempPath(), "lumina-scan-test-" + Guid.NewGuid().ToString("N"));
        var framesDir = Path.Combine(tmpRoot, "frames");
        var folder = Path.Combine(tmpRoot, "album");
        Directory.CreateDirectory(folder);

        try
        {
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "ignore me");
            using (var bmp = new Bitmap(300, 200))
            {
                using var g = Graphics.FromImage(bmp);
                g.Clear(Color.CornflowerBlue);
                bmp.Save(Path.Combine(folder, "pic1.png"), ImageFormat.Png);
            }

            using var svc = new FilmstripService(framesDir);
            var scanned = svc.ScanFolderImages(folder);
            Assert.Single(scanned);
            Assert.Equal("pic1.png", scanned[0].SourceName);
        }
        finally
        {
            if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true);
        }
    }

    [Fact]
    public void ConfigStore_DefaultConfigIncludesFilmstripClockAndFontFields()
    {
        var tmpCfg = Path.Combine(Path.GetTempPath(), "lumina-cfg-" + Guid.NewGuid().ToString("N"), "config.json");
        try
        {
            var store = new ConfigStore(tmpCfg);
            var cfg = store.LoadOrCreateDefault("zh-CN");
            Assert.Equal("", cfg["appearance"]!["uiFont"]!.GetValue<string>());
            Assert.Equal("liquid-glass", cfg["desktop"]!["clockStyle"]!.GetValue<string>());
            Assert.Equal("C", cfg["desktop"]!["filmstrip"]!["style"]!.GetValue<string>());
            Assert.False(cfg["desktop"]!["filmstrip"]!["enabled"]!.GetValue<bool>());
            Assert.False(cfg["desktop"]!["loveTimer"]!["enabled"]!.GetValue<bool>());
        }
        finally
        {
            var dir = Path.GetDirectoryName(tmpCfg);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
