using System.Diagnostics;

namespace Clipwell.Interop;

/// <summary>The window that was in front before the bar opened, and how to give
/// the focus back to it.</summary>
internal readonly record struct TargetWindow(IntPtr Handle, string? ProcessPath, string? AppName)
{
    public bool IsAlive => Handle != IntPtr.Zero && Native.IsWindow(Handle);
}

internal static class WindowFocus
{
    public static IntPtr Current => Native.GetForegroundWindow();

    public static bool IsOurs(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        return pid == (uint)Environment.ProcessId;
    }

    /// <summary>Who owns this window, for the card header and the
    /// "Paste into ‹app›" menu item.</summary>
    public static TargetWindow Describe(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return new TargetWindow(IntPtr.Zero, null, null);

        var path = ProcessPath(hwnd);
        var name = FriendlyName(path);

        // Store apps all run their windows through ApplicationFrameHost, whose
        // description ("Application Frame Host") is useless as a source name —
        // the window title is what the user recognises.
        if (path is not null
            && Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            var title = WindowTitle(hwnd);
            if (!string.IsNullOrWhiteSpace(title)) name = title;
        }

        return new TargetWindow(hwnd, path, name);
    }

    public static string? ProcessPath(IntPtr hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return null;

        var handle = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;   // protected or elevated process
        try
        {
            var buffer = new char[1024];
            var size = (uint)buffer.Length;
            return Native.QueryFullProcessImageName(handle, 0, buffer, ref size)
                ? new string(buffer, 0, (int)size)
                : null;
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }

    /// <summary>"Google Chrome" rather than "chrome.exe".</summary>
    public static string? FriendlyName(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var description = info.FileDescription;
            if (!string.IsNullOrWhiteSpace(description)) return description.Trim();
        }
        catch (Exception ex)
        {
            Log.Error($"could not read version info for {path}", ex);
        }
        return Path.GetFileNameWithoutExtension(path);
    }

    public static string WindowTitle(IntPtr hwnd)
    {
        var buffer = new char[512];
        var length = Native.GetWindowText(hwnd, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    /// <summary>
    /// Put a window back in front. A plain SetForegroundWindow is refused when
    /// the caller is not the foreground process, which is exactly our situation
    /// after the bar closes — attaching to the target's input queue for the
    /// call is the long-standing way to make it stick.
    /// </summary>
    public static bool Activate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;

        if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);

        if (Native.SetForegroundWindow(hwnd)) return true;

        var foreground = Native.GetForegroundWindow();
        var targetThread = Native.GetWindowThreadProcessId(foreground, out _);
        var ourThread = Native.GetCurrentThreadId();
        var attached = targetThread != 0 && targetThread != ourThread
                       && Native.AttachThreadInput(ourThread, targetThread, true);
        try
        {
            Native.BringWindowToTop(hwnd);
            Native.SetForegroundWindow(hwnd);
            Native.SetActiveWindow(hwnd);
            Native.SetFocus(hwnd);
        }
        finally
        {
            if (attached) Native.AttachThreadInput(ourThread, targetThread, false);
        }
        return Native.GetForegroundWindow() == hwnd;
    }
}
