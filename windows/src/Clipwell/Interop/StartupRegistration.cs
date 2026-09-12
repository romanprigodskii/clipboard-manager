using Microsoft.Win32;

namespace Clipwell.Interop;

/// <summary>
/// "Launch at login" via the per-user Run key. No scheduled task, no service,
/// no admin rights — and the user can see and disable it in Task Manager's
/// Startup tab, which is where they will look for it.
/// </summary>
internal static class StartupRegistration
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Clipwell";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is string value && value.Length > 0;
        }
        catch (Exception ex)
        {
            Log.Error("could not read the startup entry", ex);
            return false;
        }
    }

    public static bool Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            if (key is null) return false;
            if (enabled)
            {
                key.SetValue(ValueName, $"\"{ExecutablePath()}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("could not change the startup entry", ex);
            return false;
        }
    }

    /// <summary>
    /// Keeps the stored command line pointing at wherever the app runs from
    /// now. Without this, moving or updating the app leaves a startup entry
    /// that silently fails.
    /// </summary>
    public static void RefreshPathIfEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true);
            if (key?.GetValue(ValueName) is not string current) return;
            var expected = $"\"{ExecutablePath()}\"";
            if (string.Equals(current, expected, StringComparison.OrdinalIgnoreCase)) return;
            key.SetValue(ValueName, expected, RegistryValueKind.String);
            Log.Write($"startup entry updated: {current} -> {expected}");
        }
        catch (Exception ex)
        {
            Log.Error("could not refresh the startup entry", ex);
        }
    }

    private static string ExecutablePath() =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Clipwell.exe");
}
