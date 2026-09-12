using System.Runtime.InteropServices;
namespace Clipwell.Interop;

/// <summary>
/// The system-wide shortcut that opens the bar (Ctrl+Shift+V — the Windows
/// counterpart of the Mac build's Cmd+Shift+V).
///
/// RegisterHotKey is the right API rather than a keyboard hook: it swallows the
/// combination so it never reaches the app underneath, it needs no special
/// privileges, and it cannot be mistaken for a keylogger by antivirus.
/// </summary>
internal sealed class HotKey : IDisposable
{
    private const int Id = 0x4357; // 'CW'

    private readonly IntPtr _hwnd;
    private bool _registered;

    public HotKey(IntPtr hwnd) => _hwnd = hwnd;

    public bool IsRegistered => _registered;

    /// <summary>Returns false when another app already owns the combination —
    /// the caller surfaces that instead of leaving a dead shortcut.</summary>
    public bool Register(uint modifiers = Native.MOD_CONTROL | Native.MOD_SHIFT, uint virtualKey = Native.VK_V)
    {
        if (_registered) return true;
        // MOD_NOREPEAT: holding the keys down must open the bar once, not
        // toggle it dozens of times.
        _registered = Native.RegisterHotKey(_hwnd, Id, modifiers | Native.MOD_NOREPEAT, virtualKey);
        if (!_registered)
        {
            Log.Write($"RegisterHotKey failed (Win32 error {Marshal.GetLastWin32Error()}).");
        }
        return _registered;
    }

    public bool Matches(IntPtr wParam) => wParam.ToInt32() == Id;

    public void Dispose()
    {
        if (!_registered) return;
        Native.UnregisterHotKey(_hwnd, Id);
        _registered = false;
    }
}
