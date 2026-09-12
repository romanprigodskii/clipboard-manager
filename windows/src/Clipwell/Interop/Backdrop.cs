using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Clipwell.Interop;

/// <summary>
/// The translucent panel look. macOS gets it from NSVisualEffectView; on
/// Windows there are two different APIs depending on the build, and a plain
/// opaque fallback for anything older.
/// </summary>
internal static class Backdrop
{
    /// <summary>
    /// Applies the best available blur. Returns false when none is available,
    /// in which case the window must paint an opaque background — a window
    /// with transparent pixels and no backdrop renders black.
    /// </summary>
    public static bool Apply(Window window, bool dark)
    {
        var handle = Handle(window);
        if (handle == IntPtr.Zero) return false;
        return Apply(handle, dark);
    }

    public static bool Apply(IntPtr handle, bool dark)
    {
        UseDarkTitleBar(handle, dark);

        // Windows 11 22H2+: the documented system backdrop. "Transient window"
        // is the acrylic variant meant for flyouts — exactly what the bar is.
        if (Environment.OSVersion.Version.Build >= 22621)
        {
            var backdrop = Native.DWMSBT_TRANSIENTWINDOW;
            if (Native.DwmSetWindowAttribute(handle, Native.DWMWA_SYSTEMBACKDROP_TYPE,
                                             ref backdrop, sizeof(int)) == 0)
            {
                return true;
            }
        }

        // Windows 10 1803+ / early 11: the undocumented (but universally used)
        // accent policy. Guarded because it is not a contract.
        return TryAcrylicAccent(handle, dark);
    }

    private static bool TryAcrylicAccent(IntPtr handle, bool dark)
    {
        // AABBGGRR. The tint has to carry most of the opacity: the blur behind
        // it is strong, and text over unmuted acrylic is unreadable.
        var tint = dark ? 0xB0201F1Fu : 0xB0F3F3F3u;
        var policy = new Native.AccentPolicy
        {
            AccentState = Native.ACCENT_ENABLE_ACRYLICBLURBEHIND,
            AccentFlags = 2,
            GradientColor = tint,
            AnimationId = 0,
        };

        var size = Marshal.SizeOf<Native.AccentPolicy>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, buffer, false);
            var data = new Native.WindowCompositionAttributeData
            {
                Attribute = Native.WCA_ACCENT_POLICY,
                Data = buffer,
                SizeOfData = size,
            };
            return Native.SetWindowCompositionAttribute(handle, ref data) != 0;
        }
        catch (Exception ex)
        {
            Log.Error("SetWindowCompositionAttribute failed", ex);
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Dark title bar and borders for the regular windows (settings,
    /// dialogs). Silently ignored before Windows 10 1809.</summary>
    public static void UseDarkTitleBar(IntPtr handle, bool dark)
    {
        var value = dark ? 1 : 0;
        Native.DwmSetWindowAttribute(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
    }

    public static void SetCorners(IntPtr handle, int preference)
    {
        var value = preference;
        Native.DwmSetWindowAttribute(handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int));
    }

    public static IntPtr Handle(Window window) =>
        new WindowInteropHelper(window).Handle;

    /// <summary>
    /// Keeps a window out of the taskbar, Alt+Tab and the task view. WPF's
    /// ShowInTaskbar=false already sets an owner window, but the tool-window bit
    /// is what actually hides a topmost panel from Alt+Tab.
    /// </summary>
    public static void MakeToolWindow(IntPtr handle)
    {
        var style = Native.GetWindowLong(handle, Native.GWL_EXSTYLE).ToInt64();
        style |= Native.WS_EX_TOOLWINDOW;
        style &= ~(long)Native.WS_EX_APPWINDOW;
        Native.SetWindowLong(handle, Native.GWL_EXSTYLE, new IntPtr(style));
    }
}
