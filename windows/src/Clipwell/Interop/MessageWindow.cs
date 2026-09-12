using System.Windows.Interop;

namespace Clipwell.Interop;

/// <summary>
/// One invisible top-level window that owns everything Win32 talks to us
/// through: the hot key, clipboard-update notifications, tray icon callbacks,
/// the "Explorer restarted" broadcast and messages from a second instance.
///
/// It is deliberately NOT a message-only (HWND_MESSAGE) window: those never
/// receive broadcast messages, and "TaskbarCreated" — the signal that the tray
/// icon has to be re-added after Explorer restarts — is a broadcast.
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private const int WS_POPUP = unchecked((int)0x80000000);

    private readonly HwndSource _source;

    public MessageWindow(string name)
    {
        var parameters = new HwndSourceParameters(name)
        {
            Width = 1,
            Height = 1,
            PositionX = -32000,
            PositionY = -32000,
            WindowStyle = WS_POPUP,                       // created hidden
            ExtendedWindowStyle = Native.WS_EX_TOOLWINDOW, // never in Alt+Tab
        };
        _source = new HwndSource(parameters);
        _source.AddHook(Hook);
    }

    public IntPtr Handle => _source.Handle;

    /// <summary>Return true from a handler to mark the message handled.</summary>
    public event Func<int, IntPtr, IntPtr, bool>? Message;

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        var subscribers = Message;
        if (subscribers is null) return IntPtr.Zero;
        foreach (var subscriber in subscribers.GetInvocationList().Cast<Func<int, IntPtr, IntPtr, bool>>())
        {
            try
            {
                if (!subscriber(msg, wParam, lParam)) continue;
                handled = true;
                return IntPtr.Zero;
            }
            catch (Exception ex)
            {
                // A throwing handler would otherwise bubble into the Win32
                // message pump, where WPF turns it into a crash.
                Log.Error($"message handler failed (msg 0x{msg:X})", ex);
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        _source.RemoveHook(Hook);
        _source.Dispose();
    }
}
