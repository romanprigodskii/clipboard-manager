using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clipwell.Interop;

/// <summary>
/// Icons for the source app (card header) and for file items (card body), taken
/// from the shell so they look exactly like they do in Explorer.
/// </summary>
internal static class ShellIcon
{
    /// <summary>Icon of an executable, at an exact pixel size.</summary>
    public static ImageSource? ForExecutable(string path, int size)
    {
        if (string.IsNullOrEmpty(path)) return null;
        return Extract(path, 0, size) ?? ShellFileIcon(path, large: true);
    }

    /// <summary>
    /// Icon for any path — including one that no longer exists, which matters:
    /// history outlives the files it points at, and without
    /// SHGFI_USEFILEATTRIBUTES the shell returns nothing for a deleted file
    /// instead of the generic icon for its type.
    /// </summary>
    public static ImageSource? ForFile(string path, int size)
    {
        if (string.IsNullOrEmpty(path)) return null;

        var isDirectory = false;
        var exists = false;
        try
        {
            isDirectory = Directory.Exists(path);
            exists = isDirectory || File.Exists(path);
        }
        catch (Exception ex)
        {
            Log.Error($"could not stat {path}", ex);
        }

        var attributes = isDirectory ? Native.FILE_ATTRIBUTE_DIRECTORY : Native.FILE_ATTRIBUTE_NORMAL;
        var flags = Native.SHGFI_ICONLOCATION;
        if (!exists) flags |= Native.SHGFI_USEFILEATTRIBUTES;

        var info = new Native.SHFILEINFO();
        if (Native.SHGetFileInfo(path, attributes, ref info, Marshal.SizeOf<Native.SHFILEINFO>(), flags) != IntPtr.Zero
            && !string.IsNullOrEmpty(info.szDisplayName))
        {
            // The shell told us which icon file and index to use, so we can ask
            // for the exact size we need instead of stretching a 32px icon.
            var icon = Extract(info.szDisplayName, info.iIcon, size);
            if (icon is not null) return icon;
        }

        return ShellFileIcon(path, large: size > 20, exists: exists, isDirectory: isDirectory);
    }

    private static ImageSource? Extract(string file, int index, int size)
    {
        var handles = new IntPtr[1];
        try
        {
            var count = Native.PrivateExtractIcons(file, index, size, size, handles, null, 1, 0);
            if (count == 0 || handles[0] == IntPtr.Zero) return null;
            return FromHIcon(handles[0]);
        }
        catch (Exception ex)
        {
            Log.Error($"PrivateExtractIcons failed for {file}", ex);
            return null;
        }
    }

    private static ImageSource? ShellFileIcon(string path, bool large, bool exists = true, bool isDirectory = false)
    {
        var info = new Native.SHFILEINFO();
        var flags = Native.SHGFI_ICON | (large ? Native.SHGFI_LARGEICON : Native.SHGFI_SMALLICON);
        if (!exists) flags |= Native.SHGFI_USEFILEATTRIBUTES;
        var attributes = isDirectory ? Native.FILE_ATTRIBUTE_DIRECTORY : Native.FILE_ATTRIBUTE_NORMAL;

        if (Native.SHGetFileInfo(path, attributes, ref info, Marshal.SizeOf<Native.SHFILEINFO>(), flags) == IntPtr.Zero
            || info.hIcon == IntPtr.Zero)
        {
            return null;
        }
        return FromHIcon(info.hIcon);
    }

    /// <summary>HICON to a frozen WPF image. The handle is always destroyed:
    /// leaking icon handles is how a tray app eventually kills the desktop.</summary>
    private static ImageSource? FromHIcon(IntPtr handle)
    {
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty,
                                                             BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex)
        {
            Log.Error("CreateBitmapSourceFromHIcon failed", ex);
            return null;
        }
        finally
        {
            Native.DestroyIcon(handle);
        }
    }
}
