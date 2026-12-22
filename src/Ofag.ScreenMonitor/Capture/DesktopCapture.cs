using System.Runtime.InteropServices;

namespace Ofag.ScreenMonitor.Capture;

/// <summary>
/// Windows GDI capture of one window. Two routes: PrintWindow asks the window to draw itself
/// into our bitmap (works when the window is behind another), and BitBlt from the screen
/// copies the pixels that are actually on the display. PrintWindow is tried first and its
/// result is rejected if it comes back entirely black, which is how a composited window
/// reports that it has nothing to give.
/// </summary>
public static class DesktopCapture
{
    public const int SrcCopy = 0x00CC0020;
    private const uint PwRenderFullContent = 0x00000002;
    private const uint BiRgb = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindowDC(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height, IntPtr hdcSrc, int xSrc, int ySrc, int rop);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint startScan, uint lines, byte[] bits, ref BITMAPINFOHEADER header, uint usage);

    public static bool TryGetWindowRect(IntPtr hwnd, out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;
        if (!GetWindowRect(hwnd, out var rect)) return false;
        x = rect.Left;
        y = rect.Top;
        width = rect.Right - rect.Left;
        height = rect.Bottom - rect.Top;
        return width > 0 && height > 0;
    }

    /// <summary>Captures the window. Throws when the window has no usable size.</summary>
    public static CaptureResult CaptureWindow(IntPtr hwnd)
    {
        if (!TryGetWindowRect(hwnd, out var x, out var y, out var w, out var h))
            throw new InvalidOperationException("the window has no size to capture");

        var result = new CaptureResult { WindowX = x, WindowY = y, Width = w, Height = h };

        var printed = TryPrintWindow(hwnd, w, h);
        if (printed != null && !printed.IsAllBlack())
        {
            result.Frame = printed;
            result.Method = "PrintWindow(PW_RENDERFULLCONTENT)";
            return result;
        }

        var fromScreen = CaptureScreenRect(x, y, w, h);
        result.Frame = fromScreen;
        result.Method = printed == null ? "BitBlt(screen)" : "BitBlt(screen) after PrintWindow returned an all-black bitmap";
        return result;
    }

    public static RawBitmap CaptureScreenRect(int x, int y, int width, int height)
    {
        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) throw new InvalidOperationException("GetDC(screen) failed");
        var memDc = CreateCompatibleDC(screenDc);
        var bitmap = CreateCompatibleBitmap(screenDc, width, height);
        var previous = SelectObject(memDc, bitmap);
        try
        {
            if (!BitBlt(memDc, 0, 0, width, height, screenDc, x, y, SrcCopy))
                throw new InvalidOperationException("BitBlt from the screen failed: " + Marshal.GetLastWin32Error());
            return ReadBitmap(screenDc, bitmap, width, height);
        }
        finally
        {
            SelectObject(memDc, previous);
            DeleteObject(bitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static RawBitmap? TryPrintWindow(IntPtr hwnd, int width, int height)
    {
        var windowDc = GetWindowDC(hwnd);
        if (windowDc == IntPtr.Zero) return null;
        var memDc = CreateCompatibleDC(windowDc);
        var bitmap = CreateCompatibleBitmap(windowDc, width, height);
        var previous = SelectObject(memDc, bitmap);
        try
        {
            if (!PrintWindow(hwnd, memDc, PwRenderFullContent)) return null;
            return ReadBitmap(windowDc, bitmap, width, height);
        }
        finally
        {
            SelectObject(memDc, previous);
            DeleteObject(bitmap);
            DeleteDC(memDc);
            ReleaseDC(hwnd, windowDc);
        }
    }

    private static RawBitmap ReadBitmap(IntPtr referenceDc, IntPtr bitmap, int width, int height)
    {
        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = width,
            biHeight = -height, // top-down rows
            biPlanes = 1,
            biBitCount = 32,
            biCompression = BiRgb
        };
        var buffer = new byte[width * 4 * height];
        var lines = GetDIBits(referenceDc, bitmap, 0, (uint)height, buffer, ref header, 0);
        if (lines == 0) throw new InvalidOperationException("GetDIBits returned no lines");
        return RawBitmap.FromBgra(buffer, width, height, width * 4);
    }
}

public sealed class CaptureResult
{
    public RawBitmap Frame { get; set; } = null!;
    public string Method { get; set; } = "";
    public int WindowX { get; set; }
    public int WindowY { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}
