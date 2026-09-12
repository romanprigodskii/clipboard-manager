using System.Runtime.InteropServices;

namespace Clipwell.Interop;

/// <summary>
/// The notification-area icon. Left click toggles the bar, right click opens the
/// menu — same split as the Mac build's menu-bar item.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint CallbackMessage = 0x0400 + 0x57; // WM_APP + 'W'
    private const uint IconId = 1;

    private static readonly uint TaskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");

    private readonly IntPtr _hwnd;
    private readonly string _tooltip;
    private IntPtr _icon;
    private bool _added;

    public TrayIcon(MessageWindow window, string tooltip)
    {
        _hwnd = window.Handle;
        _tooltip = tooltip;
        _icon = LoadAppIcon();
        window.Message += OnMessage;
        Add();
    }

    public event Action? LeftClick;
    public event Action? RightClick;

    private bool OnMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        // Explorer restarted (or crashed): every tray icon is gone and has to be
        // re-added, otherwise the app silently disappears from the system tray.
        if (msg == (int)TaskbarCreated)
        {
            _added = false;
            Add();
            return false; // let anyone else see it too
        }

        if (msg != (int)CallbackMessage) return false;

        // With NOTIFYICON_VERSION_4 the mouse message is in the low word of
        // lParam and the coordinates are in wParam.
        var mouseMessage = (uint)(lParam.ToInt64() & 0xFFFF);
        switch (mouseMessage)
        {
            case Native.WM_LBUTTONUP:
                LeftClick?.Invoke();
                return true;
            case Native.WM_RBUTTONUP:
            case Native.WM_CONTEXTMENU:
                RightClick?.Invoke();
                return true;
            default:
                return false;
        }
    }

    private void Add()
    {
        if (_added) return;
        var data = NewData(Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
        data.szTip = Truncate(_tooltip, 127);
        if (!Native.Shell_NotifyIcon(Native.NIM_ADD, ref data))
        {
            // Right after logon Explorer may not be ready for us yet; the
            // TaskbarCreated broadcast will bring us back.
            Log.Write($"Shell_NotifyIcon(NIM_ADD) failed (Win32 error {Marshal.GetLastWin32Error()}).");
            return;
        }
        _added = true;

        // Version 4 gives us proper coordinates and the modern tooltip.
        var version = NewData(0);
        version.uVersion = Native.NOTIFYICON_VERSION_4;
        Native.Shell_NotifyIcon(Native.NIM_SETVERSION, ref version);
    }

    /// <summary>A balloon notification (used for "the hot key is taken" and the
    /// first-run hint) — the Windows counterpart of a one-off alert.</summary>
    public void ShowBalloon(string title, string body, bool warning = false)
    {
        if (!_added) return;
        var data = NewData(Native.NIF_INFO);
        data.szInfoTitle = Truncate(title, 63);
        data.szInfo = Truncate(body, 255);
        data.dwInfoFlags = warning ? Native.NIIF_WARNING : Native.NIIF_INFO;
        Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref data);
    }

    private Native.NOTIFYICONDATA NewData(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<Native.NOTIFYICONDATA>(),
        hWnd = _hwnd,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon,
        szTip = string.Empty,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value.Substring(0, max);

    /// <summary>
    /// The icon at the size the current DPI asks for. LoadIconMetric reads the
    /// best frame out of the exe's own icon group, so the tray icon always
    /// matches the app icon — and stays sharp at 125%/150%/200%.
    /// </summary>
    private static IntPtr LoadAppIcon()
    {
        try
        {
            if (Native.LoadIconMetric(Native.GetModuleHandle(null), Native.IDI_APPLICATION_ICON,
                                      Native.LIM_SMALL, out var handle) == 0 && handle != IntPtr.Zero)
            {
                return handle;
            }
        }
        catch (Exception ex)
        {
            Log.Error("LoadIconMetric failed", ex);
        }

        // Fallback: the .ico copied next to the exe.
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Clipwell.ico");
            if (File.Exists(path))
            {
                var size = Native.GetSystemMetrics(Native.SM_CXSMICON);
                var handle = Native.LoadImage(IntPtr.Zero, path, Native.IMAGE_ICON, size, size,
                                              Native.LR_LOADFROMFILE);
                if (handle != IntPtr.Zero) return handle;
            }
        }
        catch (Exception ex)
        {
            Log.Error("loading Clipwell.ico failed", ex);
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = NewData(0);
            Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
            _added = false;
        }
        if (_icon != IntPtr.Zero)
        {
            Native.DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }
}
