using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LuminaDesk;

public static class BackdropController
{
    private static readonly Dictionary<IntPtr, string> LastAppliedSig = new();

    public static bool IsWindowsTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                writable: false);
            var val = key?.GetValue("EnableTransparency");
            return val is null || Convert.ToInt32(val) != 0;
        }
        catch
        {
            return true;
        }
    }

    public static string ResolveEffectiveMode(string? requestedMode, bool transparencyEnabled)
    {
        if (string.Equals(requestedMode, "acrylic", StringComparison.OrdinalIgnoreCase) && transparencyEnabled)
        {
            return "acrylic";
        }
        return "transparent";
    }

    public static void ExtendTransparentFrame(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);
    }

    public static void ApplyBackdrop(
        IntPtr hwnd,
        string? requestedMode,
        int width,
        int height,
        int cornerRadiusPx,
        uint tintArgb)
    {
        if (hwnd == IntPtr.Zero || width <= 0 || height <= 0) return;

        var mode = ResolveEffectiveMode(requestedMode, IsWindowsTransparencyEnabled());
        var sig = $"{mode}:{width}:{height}:{cornerRadiusPx}:{tintArgb}";
        if (LastAppliedSig.TryGetValue(hwnd, out var prev) && prev == sig)
        {
            return;
        }
        LastAppliedSig[hwnd] = sig;

        if (mode == "acrylic")
        {
            int diam = Math.Max(2, Math.Min(Math.Min(width, height), cornerRadiusPx * 2));
            var rgn = CreateRoundRectRgn(0, 0, width + 1, height + 1, diam, diam);
            if (rgn != IntPtr.Zero)
            {
                if (SetWindowRgn(hwnd, rgn, true) == 0)
                {
                    DeleteObject(rgn);
                }
            }
            SetAccent(hwnd, ACCENT_ENABLE_ACRYLICBLURBEHIND, 2, tintArgb);
        }
        else
        {
            SetAccent(hwnd, ACCENT_DISABLED, 0, 0);
            SetWindowRgn(hwnd, IntPtr.Zero, true);
            ExtendTransparentFrame(hwnd);
        }
    }

    private static void SetAccent(IntPtr hwnd, int accentState, int flags, uint gradientColor)
    {
        var accent = new ACCENT_POLICY
        {
            AccentState = accentState,
            AccentFlags = flags,
            GradientColor = gradientColor,
            AnimationId = 0,
        };
        int size = Marshal.SizeOf<ACCENT_POLICY>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WINDOWCOMPOSITIONATTRIBDATA
            {
                Attribute = WCA_ACCENT_POLICY,
                Data = ptr,
                SizeOfData = size,
            };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        catch
        {
            // Gracefully ignore if undocumented DWM API fails on unusual builds.
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_DISABLED = 0;
    private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ACCENT_POLICY
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWCOMPOSITIONATTRIBDATA
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);
    [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);
}
