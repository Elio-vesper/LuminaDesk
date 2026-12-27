using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LuminaDesk.Services;

public static class IconExtractor
{
    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string ExtractDataUri(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return "";
        var clean = filePath.Trim();
        if (Cache.TryGetValue(clean, out var cached)) return cached;
        if (!File.Exists(clean)) return "";

        try
        {
            using var icon = Icon.ExtractAssociatedIcon(clean);
            if (icon is null) return "";
            using var rawBmp = icon.ToBitmap();
            using var scaled = new Bitmap(48, 48, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(scaled))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(rawBmp, 0, 0, 48, 48);
            }

            using var ms = new MemoryStream();
            scaled.Save(ms, ImageFormat.Png);
            var uri = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
            if (Cache.Count > 400) Cache.Clear();
            Cache[clean] = uri;
            return uri;
        }
        catch
        {
            return "";
        }
    }
}
