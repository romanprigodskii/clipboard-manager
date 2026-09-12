using System.Runtime.InteropServices;

namespace Clipwell.Interop;

/// <summary>Where the bar goes: flush to the bottom edge of the monitor the user
/// is working on, full width — the same geometry as the Mac build, which slides
/// over a pinned Dock instead of stacking above it.</summary>
internal readonly record struct BarGeometry(int X, int Y, int WidthPx, int HeightPx, double Scale)
{
    public double WidthDip => WidthPx / Scale;
    public double HeightDip => HeightPx / Scale;
}

internal static class BarPlacement
{
    /// <summary>
    /// The monitor to present on: the one under the mouse pointer, because that
    /// is where the user summoned the bar. Falling back to the monitor of the
    /// window that had focus, then to the primary one.
    /// </summary>
    public static IntPtr ActiveMonitor(IntPtr previousWindow)
    {
        if (Native.GetCursorPos(out var cursor))
        {
            var monitor = Native.MonitorFromPoint(cursor, Native.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero) return monitor;
        }
        if (previousWindow != IntPtr.Zero && Native.IsWindow(previousWindow))
        {
            var monitor = Native.MonitorFromWindow(previousWindow, Native.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero) return monitor;
        }
        return Native.MonitorFromPoint(default, Native.MONITOR_DEFAULTTOPRIMARY);
    }

    /// <summary>
    /// Physical-pixel geometry for a bar <paramref name="heightDip"/> tall.
    /// Everything is computed in device pixels with the *target* monitor's DPI:
    /// on a mixed-DPI setup the window may still be scaled for the monitor it
    /// was last shown on, and using that scale is what puts the bar half off
    /// the screen.
    /// </summary>
    public static BarGeometry ForMonitor(IntPtr monitor, double heightDip)
    {
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(monitor, ref info))
        {
            // No monitor info: assume a 1080p primary at 100%.
            return new BarGeometry(0, (int)(1080 - heightDip), 1920, (int)heightDip, 1.0);
        }

        var scale = ScaleFor(monitor);
        var heightPx = (int)Math.Round(heightDip * scale);
        var bounds = info.rcMonitor;   // NOT rcWork: the bar covers the taskbar,
                                       // exactly as it covers the Dock on macOS.
        return new BarGeometry(bounds.Left, bounds.Bottom - heightPx, bounds.Width, heightPx, scale);
    }

    public static double ScaleFor(IntPtr monitor)
    {
        try
        {
            if (Native.GetDpiForMonitor(monitor, Native.MDT_EFFECTIVE_DPI, out var dpiX, out _) == 0 && dpiX > 0)
            {
                return dpiX / 96.0;
            }
        }
        catch (Exception ex)
        {
            Log.Error("GetDpiForMonitor failed", ex);
        }
        return 1.0;
    }

    /// <summary>Work area of a monitor in device pixels — used to centre the
    /// preview and the dialogs.</summary>
    public static Native.RECT WorkArea(IntPtr monitor)
    {
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        return Native.GetMonitorInfo(monitor, ref info) ? info.rcWork : new Native.RECT();
    }
}
