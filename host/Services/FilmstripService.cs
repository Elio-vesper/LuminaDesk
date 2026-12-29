using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace LuminaDesk.Services;

public sealed record FilmstripPhotoDto(
    string Id,
    string FileName,
    string SourceName,
    long AddedAt);

public sealed class FilmstripService : IDisposable
{
    public const string VirtualHostName = "filmstrip.lumina.local";
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif",
    };

    private readonly string _framesDir;
    private readonly object _watchGate = new();
    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounceTimer;
    private string _watchedPath = "";

    public event Action<string>? WatchedFolderChanged;

    public FilmstripService(string? framesDir = null)
    {
        _framesDir = framesDir ?? GetDefaultFramesDirectory();
        Directory.CreateDirectory(_framesDir);
    }

    public string FramesDir => _framesDir;

    public static string GetDefaultFramesDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LuminaDesk",
            "filmstrip",
            "frames");
    }

    public static string EnsureFramesDirectory()
    {
        var dir = GetDefaultFramesDirectory();
        Directory.CreateDirectory(dir);
        return dir;
    }

    public List<FilmstripPhotoDto> ImportImageFiles(IEnumerable<string> sourcePaths)
    {
        Directory.CreateDirectory(_framesDir);
        var imported = new List<FilmstripPhotoDto>();
        foreach (var rawPath in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath)) continue;
            var ext = Path.GetExtension(rawPath);
            if (!SupportedExtensions.Contains(ext)) continue;

            try
            {
                var dto = ImportSingleFile(rawPath);
                if (dto is not null) imported.Add(dto);
            }
            catch
            {
                // Skip unreadable or corrupted image file cleanly.
            }
        }
        return imported;
    }

    private FilmstripPhotoDto? ImportSingleFile(string sourcePath)
    {
        byte[] bytes = File.ReadAllBytes(sourcePath);
        if (bytes.Length == 0) return null;

        string hashHex = Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();
        string sourceName = Path.GetFileName(sourcePath);
        string ext = Path.GetExtension(sourcePath).ToLowerInvariant();

        // WebP files are rendered natively by WebView2 if System.Drawing cannot decode them.
        if (ext == ".webp")
        {
            string webpName = $"frame_{hashHex}.webp";
            string dstWebp = Path.Combine(_framesDir, webpName);
            if (!File.Exists(dstWebp)) File.WriteAllBytes(dstWebp, bytes);
            return new FilmstripPhotoDto(hashHex, webpName, sourceName, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        string fileName = $"frame_{hashHex}.jpg";
        string dstPath = Path.Combine(_framesDir, fileName);
        if (!File.Exists(dstPath))
        {
            using var ms = new MemoryStream(bytes);
            using var rawImg = Image.FromStream(ms, useEmbeddedColorManagement: true, validateImageData: false);
            ApplyExifOrientation(rawImg);

            using var rgbBmp = new Bitmap(rawImg.Width, rawImg.Height, PixelFormat.Format24bppRgb);
            using (var g0 = Graphics.FromImage(rgbBmp))
            {
                g0.DrawImage(rawImg, 0, 0, rawImg.Width, rawImg.Height);
            }

            Rectangle cropRect = ComputeTrimLetterboxRect(rgbBmp);
            const int maxSide = 600;
            int outW = cropRect.Width;
            int outH = cropRect.Height;
            if (Math.Max(outW, outH) > maxSide)
            {
                double scale = (double)maxSide / Math.Max(outW, outH);
                outW = Math.Max(64, (int)Math.Round(outW * scale));
                outH = Math.Max(64, (int)Math.Round(outH * scale));
            }

            using var finalBmp = new Bitmap(outW, outH, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(finalBmp))
            {
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(rgbBmp, new Rectangle(0, 0, outW, outH), cropRect, GraphicsUnit.Pixel);
            }

            SaveJpeg(finalBmp, dstPath, 90L);
        }

        return new FilmstripPhotoDto(hashHex, fileName, sourceName, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public List<FilmstripPhotoDto> ScanFolderImages(string folderPath, int maxFiles = 120)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return new List<FilmstripPhotoDto>();
        }

        var files = Directory.EnumerateFiles(folderPath, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => SupportedExtensions.Contains(Path.GetExtension(f)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Take(maxFiles)
            .ToList();

        return ImportImageFiles(files);
    }

    public bool DeleteFrameFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        string safe = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safe) || safe != fileName) return false;
        string full = Path.Combine(_framesDir, safe);
        try
        {
            if (File.Exists(full)) File.Delete(full);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void ConfigureFolderWatcher(string? folderPath)
    {
        string normalized = string.IsNullOrWhiteSpace(folderPath) ? "" : folderPath.Trim();
        lock (_watchGate)
        {
            if (string.Equals(_watchedPath, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            StopWatcherLocked();
            _watchedPath = normalized;

            if (string.IsNullOrEmpty(normalized) || !Directory.Exists(normalized))
            {
                return;
            }

            try
            {
                var w = new FileSystemWatcher(normalized)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                    EnableRaisingEvents = true,
                };
                w.Created += OnWatcherEvent;
                w.Renamed += OnWatcherEvent;
                w.Changed += OnWatcherEvent;
                _watcher = w;
            }
            catch
            {
                _watcher = null;
            }
        }
    }

    private void OnWatcherEvent(object sender, FileSystemEventArgs e)
    {
        if (!SupportedExtensions.Contains(Path.GetExtension(e.FullPath))) return;
        lock (_watchGate)
        {
            _debounceTimer?.Dispose();
            var target = _watchedPath;
            _debounceTimer = new System.Threading.Timer(_ =>
            {
                if (!string.IsNullOrWhiteSpace(target))
                {
                    WatchedFolderChanged?.Invoke(target);
                }
            }, null, 650, Timeout.Infinite);
        }
    }

    private void StopWatcherLocked()
    {
        _debounceTimer?.Dispose();
        _debounceTimer = null;
        if (_watcher is not null)
        {
            try
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
            }
            catch { }
            _watcher = null;
        }
    }

    public static List<string> ListInstalledFontFamilies()
    {
        try
        {
            using var col = new InstalledFontCollection();
            return col.Families
                .Select(f => f.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    public static int MergePhotosIntoConfig(JsonObject config, IEnumerable<FilmstripPhotoDto> incoming)
    {
        if (config["desktop"] is not JsonObject desk)
        {
            desk = new JsonObject();
            config["desktop"] = desk;
        }
        if (desk["filmstrip"] is not JsonObject fs)
        {
            fs = new JsonObject();
            desk["filmstrip"] = fs;
        }
        if (fs["photos"] is not JsonArray arr)
        {
            arr = new JsonArray();
            fs["photos"] = arr;
        }

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in arr)
        {
            var fn = node?["fileName"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(fn)) existing.Add(fn);
        }

        int added = 0;
        foreach (var dto in incoming)
        {
            if (existing.Contains(dto.FileName)) continue;
            existing.Add(dto.FileName);
            arr.Add(new JsonObject
            {
                ["id"] = dto.Id,
                ["fileName"] = dto.FileName,
                ["sourceName"] = dto.SourceName,
                ["addedAt"] = dto.AddedAt,
            });
            added++;
        }
        return added;
    }

    private static Rectangle ComputeTrimLetterboxRect(Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        if (w < 40 || h < 40) return new Rectangle(0, 0, w, h);

        int sampleStepX = Math.Max(1, w / 48);
        int top = 0;
        while (top < h / 5 && IsDarkRow(bmp, top, sampleStepX)) top++;
        int bot = h - 1;
        while (bot > h - h / 5 && bot > top + h / 2 && IsDarkRow(bmp, bot, sampleStepX)) bot--;

        int croppedH = bot - top + 1;
        if (croppedH < h * 0.6) return new Rectangle(0, 0, w, h);
        return new Rectangle(0, top, w, croppedH);
    }

    private static bool IsDarkRow(Bitmap bmp, int y, int stepX)
    {
        long sum = 0;
        int count = 0;
        for (int x = 0; x < bmp.Width; x += stepX)
        {
            Color c = bmp.GetPixel(x, y);
            sum += (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
            count++;
        }
        return count > 0 && (sum / count) < 22;
    }

    private static void ApplyExifOrientation(Image img)
    {
        const int orientationId = 0x0112;
        if (!img.PropertyIdList.Contains(orientationId)) return;
        try
        {
            var prop = img.GetPropertyItem(orientationId);
            if (prop?.Value is null || prop.Value.Length < 2) return;
            int val = BitConverter.ToUInt16(prop.Value, 0);
            var rf = val switch
            {
                2 => RotateFlipType.RotateNoneFlipX,
                3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone,
                7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone,
            };
            if (rf != RotateFlipType.RotateNoneFlipNone)
            {
                img.RotateFlip(rf);
            }
        }
        catch { }
    }

    private static void SaveJpeg(Bitmap bmp, string path, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
        if (codec is null)
        {
            bmp.Save(path, ImageFormat.Jpeg);
            return;
        }
        using var ep = new EncoderParameters(1);
        ep.Param[0] = new EncoderParameter(Encoder.Quality, quality);
        var tmp = path + ".tmp";
        bmp.Save(tmp, codec, ep);
        File.Move(tmp, path, overwrite: true);
    }

    public void Dispose()
    {
        lock (_watchGate)
        {
            StopWatcherLocked();
        }
    }
}
