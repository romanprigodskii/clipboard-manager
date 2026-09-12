using System.Windows.Media;
using Microsoft.Win32;

namespace Clipwell.Interop;

/// <summary>Light/dark mode and the accent colour, read from where Windows
/// actually keeps them.</summary>
internal static class SystemTheme
{
    /// <summary>Fallback accent: Clipwell's own teal, from the app icon.</summary>
    public static readonly Color BrandAccent = Color.FromRgb(0x14, 0xA5, 0xA0);

    public static bool IsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            // The value is missing on some LTSC/Server installs, where light is
            // the only theme.
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex)
        {
            Log.Error("could not read the theme setting", ex);
            return false;
        }
    }

    public static Color Accent()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int stored)
            {
                // Stored as 0xAABBGGRR.
                var value = unchecked((uint)stored);
                var r = (byte)(value & 0xFF);
                var g = (byte)((value >> 8) & 0xFF);
                var b = (byte)((value >> 16) & 0xFF);
                if (r != 0 || g != 0 || b != 0) return Color.FromRgb(r, g, b);
            }
        }
        catch (Exception ex)
        {
            Log.Error("could not read the accent colour", ex);
        }

        try
        {
            if (Native.DwmGetColorizationColor(out var colorization, out _) == 0)
            {
                var r = (byte)((colorization >> 16) & 0xFF);
                var g = (byte)((colorization >> 8) & 0xFF);
                var b = (byte)(colorization & 0xFF);
                if (r != 0 || g != 0 || b != 0) return Color.FromRgb(r, g, b);
            }
        }
        catch (Exception ex)
        {
            Log.Error("DwmGetColorizationColor failed", ex);
        }

        return BrandAccent;
    }

    /// <summary>True when the message is Windows telling us the theme changed.</summary>
    public static bool IsThemeChange(int msg, IntPtr lParam)
    {
        if (msg != Native.WM_SETTINGCHANGE || lParam == IntPtr.Zero) return false;
        try
        {
            var setting = System.Runtime.InteropServices.Marshal.PtrToStringUni(lParam);
            return setting is "ImmersiveColorSet" or "WindowsThemeElement";
        }
        catch
        {
            return false;
        }
    }
}
