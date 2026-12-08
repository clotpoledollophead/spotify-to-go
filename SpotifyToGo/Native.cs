using System;
using System.Runtime.InteropServices;

namespace SpotifyToGo;

internal static class Native
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    internal static bool ExcludeFromPeek(IntPtr window)
    {
        var exclude = 1;
        // DWMWA_EXCLUDED_FROM_PEEK: keep this window visible while other
        // taskbar thumbnails or desktop previews invoke Windows Peek.
        return DwmSetWindowAttribute(window, 12, ref exclude, sizeof(int)) >= 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    internal static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    internal static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    internal static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    internal static Rect Place(Rect bar, Rect tray, int width, int height, string anchor, int offset)
    {
        width = Math.Min(width, bar.Width);
        var right = tray.Width > 0 && tray.Left > bar.Left ? tray.Left : bar.Right;
        var x = anchor switch
        {
            "Left" => bar.Left + 64,
            "Center" => bar.Left + (bar.Width - width) / 2,
            _ => right - width - 8
        };
        x = (int)Math.Clamp((long)x + offset, bar.Left, Math.Max(bar.Left, bar.Right - width));
        return new Rect { Left = x, Top = bar.Top + (bar.Height - height) / 2, Right = x + width,
            Bottom = bar.Top + (bar.Height - height) / 2 + height };
    }

    internal static bool Covers(Rect foreground, Rect monitor) =>
        foreground.Left <= monitor.Left && foreground.Top <= monitor.Top &&
        foreground.Right >= monitor.Right && foreground.Bottom >= monitor.Bottom;
}
