using System.Runtime.InteropServices;

namespace Clipwell.Interop;

/// <summary>Synthesises Ctrl+V into whatever window is in front.</summary>
internal static class KeyboardPaste
{
    /// <summary>Tags our own injected events, so they are recognisable in a
    /// trace and can never be mistaken for the user's typing.</summary>
    private static readonly IntPtr Signature = new(0x43570001);

    /// <summary>
    /// Modifiers the user may still be physically holding when the paste fires.
    /// This matters: the hot key is Ctrl+Shift+V and "paste as plain text" is
    /// Shift+Enter, so Shift is often down — and a target app that sees
    /// Ctrl+Shift+V does something else entirely (in VS Code it opens the
    /// Markdown preview). Releasing them first is what makes the keystroke the
    /// plain Ctrl+V we mean.
    /// </summary>
    private static readonly ushort[] StuckModifiers =
    {
        Native.VK_SHIFT, Native.VK_LSHIFT, Native.VK_RSHIFT,
        Native.VK_MENU, Native.VK_LMENU, Native.VK_RMENU,
        Native.VK_LWIN, Native.VK_RWIN,
        Native.VK_CONTROL, Native.VK_LCONTROL, Native.VK_RCONTROL,
    };

    /// <summary>
    /// Returns false when Windows refused the input — which happens when the
    /// target window belongs to an elevated process (UIPI). The item is on the
    /// clipboard either way, so the caller just tells the user to press Ctrl+V.
    /// </summary>
    public static bool SendCtrlV()
    {
        var inputs = new List<Native.INPUT>();

        foreach (var key in StuckModifiers)
        {
            if (IsPhysicallyDown(key)) inputs.Add(Key(key, up: true));
        }

        // A plain virtual-key V with its matching scan code: correct under any
        // keyboard layout, including Russian, where the physical V key still
        // reports VK_V. (The Mac build learned the same lesson the hard way —
        // overriding the character broke the shortcut.)
        inputs.Add(Key(Native.VK_CONTROL, up: false));
        inputs.Add(Key(Native.VK_V, up: false));
        inputs.Add(Key(Native.VK_V, up: true));
        inputs.Add(Key(Native.VK_CONTROL, up: true));

        var array = inputs.ToArray();
        var sent = Native.SendInput((uint)array.Length, array, Marshal.SizeOf<Native.INPUT>());
        if (sent == array.Length) return true;

        Log.Write($"SendInput sent {sent}/{array.Length} events " +
                  $"(Win32 error {Marshal.GetLastWin32Error()}) — the target window is probably elevated.");
        return false;
    }

    private static bool IsPhysicallyDown(ushort virtualKey) =>
        (Native.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static Native.INPUT Key(ushort virtualKey, bool up) => new()
    {
        type = Native.INPUT_KEYBOARD,
        U = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT
            {
                wVk = virtualKey,
                wScan = (ushort)Native.MapVirtualKey(virtualKey, Native.MAPVK_VK_TO_VSC),
                dwFlags = up ? Native.KEYEVENTF_KEYUP : 0,
                time = 0,
                dwExtraInfo = Signature,
            },
        },
    };
}
