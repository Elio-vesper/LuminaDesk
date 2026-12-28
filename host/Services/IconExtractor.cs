using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LuminaDesk.Services;

public sealed record ShortcutInfo(string TargetPath, string Arguments, string IconFilePath);

public static class IconExtractor
{
    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, ShortcutInfo> ShortcutCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Guid ShellItemImageFactoryGuid = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int cx;
        public int cy;
        public NativeSize(int w, int h) { cx = w; cy = h; }
    }

    [Flags]
    private enum Siigbf
    {
        ResizeToFit = 0x00,
        BiggerSizeOk = 0x01,
        IconOnly = 0x04,
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage([In, MarshalAs(UnmanagedType.Struct)] NativeSize size, [In] Siigbf flags, out IntPtr phbm);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        in Guid riid,
        out IShellItemImageFactory ppv);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr hObject, int nCount, out NativeBitmap lpObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    public static void ClearCache()
    {
        Cache.Clear();
        ShortcutCache.Clear();
    }

    public static ShortcutInfo ResolveShortcutInfo(string? lnkPath)
    {
        if (string.IsNullOrWhiteSpace(lnkPath)) return new ShortcutInfo("", "", "");
        var clean = lnkPath.Trim();
        if (!clean.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !File.Exists(clean))
        {
            return new ShortcutInfo("", "", "");
        }
        if (ShortcutCache.TryGetValue(clean, out var cached)) return cached;

        var info = new ShortcutInfo("", "", "");
        object? shell = null;
        object? sc = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is not null)
            {
                shell = Activator.CreateInstance(shellType);
                if (shell is not null)
                {
                    sc = shellType.InvokeMember(
                        "CreateShortcut",
                        BindingFlags.InvokeMethod,
                        null,
                        shell,
                        new object[] { clean });
                    if (sc is not null)
                    {
                        var scType = sc.GetType();
                        var target = scType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string ?? "";
                        var args = scType.InvokeMember("Arguments", BindingFlags.GetProperty, null, sc, null) as string ?? "";
                        var rawIcon = scType.InvokeMember("IconLocation", BindingFlags.GetProperty, null, sc, null) as string ?? "";
                        info = new ShortcutInfo(
                            target.Trim(),
                            args.Trim(),
                            ParseIconLocationPath(rawIcon));
                    }
                }
            }
        }
        catch
        {
            // Ignore malformed shortcuts.
        }
        finally
        {
            if (sc is not null && Marshal.IsComObject(sc)) Marshal.FinalReleaseComObject(sc);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }

        if (ShortcutCache.Count > 500) ShortcutCache.Clear();
        ShortcutCache[clean] = info;
        return info;
    }

    public static string ParseIconLocationPath(string? rawIconLocation)
    {
        if (string.IsNullOrWhiteSpace(rawIconLocation)) return "";
        var s = rawIconLocation.Trim();
        var commaIdx = s.LastIndexOf(',');
        if (commaIdx >= 0)
        {
            s = s[..commaIdx].Trim();
        }
        s = s.Trim('"');
        if (string.IsNullOrWhiteSpace(s)) return "";
        try
        {
            return Environment.ExpandEnvironmentVariables(s);
        }
        catch
        {
            return s;
        }
    }

    public static string ExtractDataUri(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return "";
        var clean = filePath.Trim();
        if (Cache.TryGetValue(clean, out var cached)) return cached;
        if (!File.Exists(clean)) return "";

        var uri = ExtractInternal(clean);
        if (Cache.Count > 500) Cache.Clear();
        Cache[clean] = uri;
        return uri;
    }

    private static string ExtractInternal(string filePath)
    {
        if (filePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var sc = ResolveShortcutInfo(filePath);
            bool iconFileExists = !string.IsNullOrEmpty(sc.IconFilePath) && File.Exists(sc.IconFilePath);
            bool targetFileExists = !string.IsNullOrEmpty(sc.TargetPath) && File.Exists(sc.TargetPath);

            // Prefer extracting directly from the target .exe when custom IconLocation is absent or broken
            // (this both heals deleted icon paths and avoids ugly shortcut overlay arrows!).
            if (targetFileExists && (!iconFileExists || sc.IconFilePath.Equals(sc.TargetPath, StringComparison.OrdinalIgnoreCase)))
            {
                var fromTarget = TryExtractFromPath(sc.TargetPath);
                if (!string.IsNullOrEmpty(fromTarget)) return fromTarget;
            }

            // If shortcut points to an existing dedicated .ico/.exe icon file, extract it cleanly.
            if (iconFileExists)
            {
                var fromIcon = TryExtractFromPath(sc.IconFilePath);
                if (!string.IsNullOrEmpty(fromIcon)) return fromIcon;
            }

            // MSIX/UWP shortcuts (e.g. ChatGPT) have empty TargetPath; Windows Shell renders their crisp tile icon.
            var fromLnk = TryExtractFromPath(filePath);
            if (!string.IsNullOrEmpty(fromLnk)) return fromLnk;

            return targetFileExists ? TryExtractFromPath(sc.TargetPath) : "";
        }

        return TryExtractFromPath(filePath);
    }

    private static string TryExtractFromPath(string path)
    {
        // 1. High-resolution crisp shell icon via IShellItemImageFactory (supports 64x64 + MSIX/UWP!)
        var viaShell = TryExtractViaShellImageFactory(path);
        if (!string.IsNullOrEmpty(viaShell)) return viaShell;

        // 2. Classic Win32 ExtractAssociatedIcon fallback
        try
        {
            using var icon = Icon.ExtractAssociatedIcon(path);
            if (icon is null) return "";
            using var rawBmp = icon.ToBitmap();
            return EncodeResizedPng(rawBmp, 64);
        }
        catch
        {
            return "";
        }
    }

    private static string TryExtractViaShellImageFactory(string path)
    {
        IShellItemImageFactory? factory = null;
        IntPtr hBitmap = IntPtr.Zero;
        try
        {
            int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, in ShellItemImageFactoryGuid, out factory);
            if (hr != 0 || factory is null) return "";

            hr = factory.GetImage(new NativeSize(64, 64), Siigbf.IconOnly | Siigbf.BiggerSizeOk, out hBitmap);
            if (hr != 0 || hBitmap == IntPtr.Zero) return "";

            using var bmp = CreateAlphaBitmapFromHBitmap(hBitmap);
            if (bmp is null) return "";
            return EncodeResizedPng(bmp, 64);
        }
        catch
        {
            return "";
        }
        finally
        {
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            if (factory is not null && Marshal.IsComObject(factory)) Marshal.FinalReleaseComObject(factory);
        }
    }

    private static Bitmap? CreateAlphaBitmapFromHBitmap(IntPtr hBitmap)
    {
        if (GetObject(hBitmap, Marshal.SizeOf<NativeBitmap>(), out var bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight <= 0)
        {
            return null;
        }

        if (bm.bmBitsPixel == 32 && bm.bmBits != IntPtr.Zero)
        {
            var width = bm.bmWidth;
            var height = bm.bmHeight;
            var stride = bm.bmWidthBytes;
            var bytes = new byte[stride * height];
            Marshal.Copy(bm.bmBits, bytes, 0, bytes.Length);

            bool hasAlpha = false;
            for (int i = 3; i < bytes.Length; i += 4)
            {
                if (bytes[i] != 0) { hasAlpha = true; break; }
            }

            if (hasAlpha)
            {
                // Shell DIB sections are bottom-up premultiplied BGRA (or top-down); detect & flip to standard top-down Bitmap
                var result = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                var data = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int y = 0; y < height; y++)
                    {
                        int srcRow = (height - 1 - y) * stride;
                        Marshal.Copy(bytes, srcRow, IntPtr.Add(data.Scan0, y * data.Stride), Math.Min(stride, data.Stride));
                    }
                }
                finally
                {
                    result.UnlockBits(data);
                }
                return result;
            }
        }

        return Image.FromHbitmap(hBitmap);
    }

    private static string EncodeResizedPng(Bitmap rawBmp, int size)
    {
        using var scaled = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImage(rawBmp, 0, 0, size, size);
        }

        using var ms = new MemoryStream();
        scaled.Save(ms, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
    }
}
