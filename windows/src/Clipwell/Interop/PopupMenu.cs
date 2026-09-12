using System.Runtime.InteropServices;

namespace Clipwell.Interop;

/// <summary>
/// A real Win32 popup menu for the tray icon.
///
/// A WPF ContextMenu hosted from an invisible window is the usual source of the
/// "tray menu won't go away when I click elsewhere" bug, because it has no
/// foreground window to lose focus to. TrackPopupMenuEx has no such problem: it
/// runs its own modal loop, dismisses on outside clicks and Esc, and supports
/// keyboard navigation for free.
/// </summary>
internal sealed class PopupMenu : IDisposable
{
    private readonly IntPtr _handle;
    private readonly List<Action?> _actions = new() { null }; // index 0 is unused: 0 means "cancelled"

    public PopupMenu() => _handle = Native.CreatePopupMenu();

    public void Add(string text, Action action, bool isChecked = false, bool enabled = true)
    {
        _actions.Add(action);
        var flags = Native.MF_STRING;
        if (isChecked) flags |= Native.MF_CHECKED;
        if (!enabled) flags |= Native.MF_GRAYED;
        Native.AppendMenu(_handle, flags, new IntPtr(_actions.Count - 1), text);
    }

    public void AddSeparator() => Native.AppendMenu(_handle, Native.MF_SEPARATOR, IntPtr.Zero, null);

    /// <summary>Shows the menu at the cursor and runs the chosen action.</summary>
    public void ShowAtCursor(IntPtr ownerWindow)
    {
        if (!Native.GetCursorPos(out var point)) return;

        // The owner must be foreground or the menu closes the instant it opens.
        Native.SetForegroundWindow(ownerWindow);

        var flags = Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_NONOTIFY;
        // Align the menu away from the taskbar edge it pops up next to.
        var monitor = Native.MonitorFromPoint(point, Native.MONITOR_DEFAULTTONEAREST);
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (Native.GetMonitorInfo(monitor, ref info))
        {
            if (point.Y > (info.rcWork.Top + info.rcWork.Bottom) / 2) flags |= Native.TPM_BOTTOMALIGN;
            if (point.X > (info.rcWork.Left + info.rcWork.Right) / 2) flags |= Native.TPM_RIGHTALIGN;
        }

        var chosen = Native.TrackPopupMenuEx(_handle, flags, point.X, point.Y, ownerWindow, IntPtr.Zero);

        // Documented dance: without this the menu's owner keeps a stale
        // internal state and the next popup misbehaves.
        Native.PostMessage(ownerWindow, 0x0000 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero);

        if (chosen <= 0 || chosen >= _actions.Count) return;
        _actions[chosen]?.Invoke();
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) Native.DestroyMenu(_handle);
    }
}
