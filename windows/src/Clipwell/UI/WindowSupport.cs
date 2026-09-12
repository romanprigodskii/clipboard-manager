using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Clipwell.Interop;

namespace Clipwell.UI;

/// <summary>
/// Shared behaviour for the app's regular windows (settings, dialogs, alerts).
///
/// A tray app is usually not the foreground process, so a window it opens can
/// appear *behind* whatever the user was doing. These helpers make every dialog
/// land in front, on the right monitor, wearing the right theme.
/// </summary>
internal static class WindowSupport
{
    /// <summary>Call from OnSourceInitialized.</summary>
    public static void Prepare(Window window, bool toolWindow = true)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        Backdrop.UseDarkTitleBar(handle, Theme.IsDark);
        Backdrop.SetCorners(handle, Native.DWMWCP_ROUND);
        // Keep dialogs out of Alt+Tab: they belong to a tray app, and a stray
        // entry there is confusing.
        if (toolWindow) Backdrop.MakeToolWindow(handle);

        window.Icon ??= LoadAppIcon();
    }

    /// <summary>
    /// Centres a window on the monitor the user is working on, in device
    /// pixels — WPF's CenterScreen uses the primary display, which is the wrong
    /// one as soon as a second monitor exists.
    /// </summary>
    public static void CenterOnActiveMonitor(Window window, IntPtr nearWindow = default)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        // A SizeToContent window has not been measured yet when this runs from
        // OnSourceInitialized, and centring on a size of zero would park it in
        // the top-left corner.
        window.UpdateLayout();

        var monitor = BarPlacement.ActiveMonitor(nearWindow);
        var work = BarPlacement.WorkArea(monitor);
        if (work.Width <= 0 || work.Height <= 0) return;

        var scale = BarPlacement.ScaleFor(monitor);
        var width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        var height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        var widthPx = (int)Math.Round(width * scale);
        var heightPx = (int)Math.Round(height * scale);
        if (widthPx <= 0 || heightPx <= 0) return;

        var x = work.Left + (work.Width - widthPx) / 2;
        var y = work.Top + (work.Height - heightPx) / 2;
        Native.SetWindowPos(handle, IntPtr.Zero, x, y, widthPx, heightPx,
                            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    /// <summary>Show and actually get in front.</summary>
    public static void ShowInFront(Window window)
    {
        window.Show();
        CenterOnActiveMonitor(window);
        window.Activate();
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero) WindowFocus.Activate(handle);
    }

    public static ImageSource? LoadAppIcon(int size = 48)
    {
        var path = Environment.ProcessPath;
        return path is null ? null : ShellIcon.ForExecutable(path, size);
    }
}
