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

    private readonly object _scanGate = new();
    private sealed record CacheEntry(long Length, long LastWrite, FilmstripPhotoDto Photo);
    private Dictionary<string, CacheEntry> _cache = new(StringComparer.OrdinalIgnoreCase);
    private string _cacheFolder = "";
    private HashSet<string> _dirty = new(StringComparer.OrdinalIgnoreCase);
    private bool _invalidateAll, _scanning, _queued, _disposed;
    private long _watchGeneration, _timerTicket;
    public event Action<string, long, IReadOnlyList<FilmstripPhotoDto>>? WatchedPhotosReady;
    public long WatchGeneration { get { lock (_watchGate) return _watchGeneration; } }
    public bool IsCurrentWatch(string folder, long generation)
    {
        lock (_watchGate) return !_disposed && generation == _watchGeneration &&
            string.Equals(folder, _watchedPath, StringComparison.OrdinalIgnoreCase);
    }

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

    // Manual sync always reads the source again, including same-size/same-timestamp edits.
    // Watcher passes additionally invalidate exact changed paths and rescan on overflow.
    public List<FilmstripPhotoDto> ScanFolderImages(string folderPath, int maxFiles = 120)
        => ScanFolder(folderPath, maxFiles, force: true, null);

    private List<FilmstripPhotoDto> ScanFolder(string folder, int maxFiles, bool force, HashSet<string>? dirty)
    {
        var result = new List<FilmstripPhotoDto>();
        lock (_scanGate)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return result;
            var next = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
            bool reuse = !force && string.Equals(_cacheFolder, folder, StringComparison.OrdinalIgnoreCase);
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder)
                    .Where(f => SupportedExtensions.Contains(Path.GetExtension(f)))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Take(maxFiles))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        long length = info.Length, stamp = info.LastWriteTimeUtc.Ticks;
                        CacheEntry? entry;
                        if (!reuse || dirty?.Contains(file) == true || !_cache.TryGetValue(file, out entry) ||
                            entry.Length != length || entry.LastWrite != stamp ||
                            !File.Exists(Path.Combine(_framesDir, entry.Photo.FileName)))
                        {
                            var photo = ImportSingleFile(file);
                            if (photo is null) continue;
                            info.Refresh();
                            if (!info.Exists || info.Length != length || info.LastWriteTimeUtc.Ticks != stamp) continue;
                            entry = new CacheEntry(length, stamp, photo);
                        }
                        next[file] = entry;
                        result.Add(entry.Photo);
                    }
                    catch (Exception) { /* Unreadable/bad source; retry on the next notification or sync. */ }
                }
                _cacheFolder = folder;
                _cache = next;
            }
            catch (IOException) { return new(); }
            catch (UnauthorizedAccessException) { return new(); }
        }
        return result;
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
            if (_disposed) return;
            if (string.Equals(_watchedPath, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            StopWatcherLocked();
            _watchedPath = normalized;
            _watchGeneration++;
            _dirty.Clear();
            _queued = false;
            _invalidateAll = true;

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
                    EnableRaisingEvents = false,
                };
                w.Created += OnWatcherEvent;
                w.Renamed += OnWatcherEvent;
                w.Changed += OnWatcherEvent;
                w.Deleted += OnWatcherEvent;
                w.Error += OnWatcherError;
                _watcher = w;
                w.EnableRaisingEvents = true;
            }
            catch
            {
                _watcher = null;
            }
        }
    }

    private void OnWatcherEvent(object sender, FileSystemEventArgs e)
    {
        bool currentSupported = SupportedExtensions.Contains(Path.GetExtension(e.FullPath));
        var renamed = e as RenamedEventArgs;
        if (!currentSupported && (renamed is null || !SupportedExtensions.Contains(Path.GetExtension(renamed.OldFullPath)))) return;
        lock (_watchGate)
        {
            if (_disposed || !ReferenceEquals(sender, _watcher)) return;
            if (!_invalidateAll)
            {
                _dirty.Add(e.FullPath);
                if (renamed is not null) _dirty.Add(renamed.OldFullPath);
                if (_dirty.Count > 512) { _dirty.Clear(); _invalidateAll = true; }
            }
            ScheduleLocked(650);
        }
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        lock (_watchGate)
        {
            if (_disposed || !ReferenceEquals(sender, _watcher)) return;
            _invalidateAll = true;
            _dirty.Clear();
            ScheduleLocked(650);
        }
    }

    public void QueueInitialScan()
    {
        lock (_watchGate)
        {
            if (!_disposed && !string.IsNullOrEmpty(_watchedPath)) ScheduleLocked(0);
        }
    }

    private void ScheduleLocked(int delay)
    {
        _queued = true;
        if (_scanning) return; // All events during a scan collapse into one trailing pass.
        _debounceTimer?.Dispose();
        var ticket = ++_timerTicket;
        _debounceTimer = new System.Threading.Timer(_ => RunQueuedScan(ticket), null, delay, Timeout.Infinite);
    }

    private void RunQueuedScan(long ticket)
    {
        string folder; long generation; bool force; HashSet<string> dirty;
        lock (_watchGate)
        {
            if (_disposed || !_queued || _scanning || ticket != _timerTicket) return;
            _scanning = true; _queued = false;
            folder = _watchedPath; generation = _watchGeneration;
            force = _invalidateAll; _invalidateAll = false;
            dirty = _dirty; _dirty = new(StringComparer.OrdinalIgnoreCase);
        }
        try
        {
            var photos = ScanFolder(folder, 120, force, dirty);
            if (IsCurrentWatch(folder, generation)) WatchedPhotosReady?.Invoke(folder, generation, photos);
        }
        catch (Exception ex)
        {
            // Exceptions from background notifications must never take down the desktop host.
            System.Diagnostics.Trace.WriteLine($"Filmstrip watcher: {ex.GetType().Name}");
        }
        finally
        {
            lock (_watchGate)
            {
                _scanning = false;
                if (_queued && !_disposed) ScheduleLocked(650);
            }
        }
    }

    private void StopWatcherLocked()
    {
        _timerTicket++;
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
            _disposed = true;
            _watchGeneration++;
            _queued = false;
            StopWatcherLocked();
        }
    }
}
