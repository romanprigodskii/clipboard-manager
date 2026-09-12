using System.Text;

namespace Clipwell.Interop;

/// <summary>
/// Append-only text log next to the history. A clipboard manager fails in ways
/// the user cannot see (a hot key that never fires, a clipboard another app is
/// holding), so leaving a trail is the difference between "it's broken" and a
/// fixable report.
/// </summary>
internal static class Log
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Gate = new();
    private static string? _path;

    public static string Path
    {
        get
        {
            if (_path is not null) return _path;
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clipwell");
            Directory.CreateDirectory(dir);
            _path = System.IO.Path.Combine(dir, "clipwell.log");
            return _path;
        }
    }

    public static void Write(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}";
        try
        {
            lock (Gate)
            {
                var path = Path;
                // Rotate by truncation: one old log is plenty, and an
                // unbounded file on someone's SSD is not our right to take.
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }
                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never be the thing that breaks the app.
        }
    }

    public static void Error(string message, Exception ex) => Write($"{message}: {ex}");
}
