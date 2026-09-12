using System.Windows.Media;
using Clipwell.Interop;

namespace Clipwell.UI;

/// <summary>
/// Icons are fetched from the shell, which touches the disk, and card visuals
/// are rebuilt often — so cache by path. Both caches are small and bounded by
/// how many distinct apps/files the history actually holds.
/// </summary>
internal static class IconCache
{
    private const int AppIconPixels = 32;   // drawn at 26 DIP in the card header
    private const int FileIconPixels = 96;  // drawn at 64 DIP, sharp at 150%

    private static readonly Dictionary<string, ImageSource?> Apps = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ImageSource?> Files = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? ForApp(string? executablePath)
    {
        if (string.IsNullOrEmpty(executablePath)) return null;
        if (Apps.TryGetValue(executablePath, out var cached)) return cached;
        var icon = ShellIcon.ForExecutable(executablePath, AppIconPixels);
        Apps[executablePath] = icon;
        return icon;
    }

    public static ImageSource? ForFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        // Key by extension where possible: a folder of 200 PDFs should not
        // produce 200 identical icons.
        var key = CacheKey(path);
        if (Files.TryGetValue(key, out var cached)) return cached;
        var icon = ShellIcon.ForFile(path, FileIconPixels);
        Files[key] = icon;
        return icon;
    }

    private static string CacheKey(string path)
    {
        try
        {
            if (Directory.Exists(path)) return "<dir>";
            var extension = Path.GetExtension(path);
            // Executables and shortcuts carry their own icon, so they cannot
            // share one per extension.
            if (extension.Length == 0
                || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".ico", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".url", StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
            return "<ext>" + extension.ToLowerInvariant();
        }
        catch
        {
            return path;
        }
    }
}
