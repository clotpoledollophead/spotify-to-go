using System;
using System.Collections.Generic;
using System.Linq;
using Forms = System.Windows.Forms;

namespace SpotifyToGo;

internal sealed record MonitorChoice(string DeviceName, string Label)
{
    public override string ToString() => Label;
}

internal static class Taskbars
{
    internal static List<MonitorChoice> Choices(string selected)
    {
        var choices = new List<MonitorChoice> { new("", "Follow primary display") };
        var screens = Forms.Screen.AllScreens;
        for (var i = 0; i < screens.Length; i++)
        {
            var screen = screens[i];
            choices.Add(new(screen.DeviceName, $"Display {i + 1}{(screen.Primary ? " · Primary" : "")} · {screen.Bounds.Width} × {screen.Bounds.Height}"));
        }
        if (!choices.Any(c => c.DeviceName == selected)) choices.Add(new(selected, "Saved display · disconnected"));
        return choices;
    }

    internal static IntPtr Find(string selected, out bool fallback)
    {
        var primary = Native.FindWindow("Shell_TrayWnd", null);
        fallback = false;
        if (string.IsNullOrEmpty(selected)) return primary;
        if (primary != IntPtr.Zero && Forms.Screen.FromHandle(primary).DeviceName.Equals(selected, StringComparison.OrdinalIgnoreCase)) return primary;
        var after = IntPtr.Zero;
        for (var i = 0; i < 32; i++)
        {
            after = Native.FindWindowEx(IntPtr.Zero, after, "Shell_SecondaryTrayWnd", null);
            if (after == IntPtr.Zero) break;
            if (Forms.Screen.FromHandle(after).DeviceName.Equals(selected, StringComparison.OrdinalIgnoreCase)) return after;
        }
        fallback = true;
        return primary;
    }
}
