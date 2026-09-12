namespace Clipwell.Interop;

/// <summary>
/// Only one Clipwell per user session: a second one would add a second tray
/// icon, fight over the hot key and write the same history file from two
/// processes. A second launch instead tells the running instance what to do and
/// exits — which doubles as the scripting hook the Mac build gets from
/// `kill -USR1` (`Clipwell.exe --toggle`).
/// </summary>
internal static class SingleInstance
{
    public enum Command
    {
        None = 0,
        Toggle = 1,
        Show = 2,
        Settings = 3,
        Quit = 4,
    }

    /// <summary>Registered messages are process-independent and unique per
    /// string, so this is the address of "the running Clipwell".</summary>
    public static readonly uint CommandMessage = Native.RegisterWindowMessage("ClipwellCommand.9F2A");

    private static Mutex? _mutex;

    /// <summary>True if this process is the first one. "Local\" scopes the name
    /// to the session, so a second signed-in user gets their own instance.</summary>
    public static bool Claim()
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: true, @"Local\Clipwell.SingleInstance.9F2A", out var created);
            if (!created)
            {
                _mutex.Dispose();
                _mutex = null;
            }
            return created;
        }
        catch (Exception ex)
        {
            // If the mutex cannot be created, running is better than refusing to.
            Log.Error("single-instance check failed", ex);
            return true;
        }
    }

    /// <summary>Broadcast to the running instance. HWND_BROADCAST reaches every
    /// top-level window; only Clipwell knows this message id.</summary>
    public static void Signal(Command command) =>
        Native.PostMessage(Native.HWND_BROADCAST, CommandMessage, new IntPtr((int)command), IntPtr.Zero);

    public static Command ParseArguments(string[] args)
    {
        foreach (var arg in args)
        {
            switch (arg.TrimStart('-', '/').ToLowerInvariant())
            {
                case "toggle": return Command.Toggle;
                case "show": return Command.Show;
                case "settings": return Command.Settings;
                case "quit":
                case "exit": return Command.Quit;
            }
        }
        return Command.None;
    }

    public static void Release()
    {
        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not the owner (only possible on an abnormal path) — nothing to do.
        }
        _mutex?.Dispose();
        _mutex = null;
    }
}
