using System.ComponentModel;
using System.Runtime.CompilerServices;
using Clipwell.Core;
using Clipwell.Interop;
using Microsoft.Win32;

namespace Clipwell.Settings;

/// <summary>
/// User settings, stored under HKCU\Software\Clipwell — the Windows equivalent
/// of UserDefaults, and somewhere the user can actually inspect or reset.
/// </summary>
public sealed class AppSettings : IStoreSettings, INotifyPropertyChanged
{
    private const string KeyPath = @"Software\Clipwell";

    public static AppSettings Shared { get; } = new();

    private Retention _retention;
    private int _maxItems;
    private bool _autoPaste;
    private bool _launchAtLogin;

    private AppSettings()
    {
        _retention = (Retention)ReadInt("Retention", (int)Retention.SevenDays);
        if (!RetentionExtensions.All.Contains(_retention)) _retention = Retention.SevenDays;
        _maxItems = Math.Clamp(ReadInt("MaxItems", 200), 20, 2000);
        _autoPaste = ReadInt("AutoPaste", 1) != 0;
        _launchAtLogin = StartupRegistration.IsEnabled();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when a setting the history store cares about changes, so
    /// it can prune immediately instead of waiting for its timer.</summary>
    public event EventHandler? Changed;

    public Retention Retention
    {
        get => _retention;
        set
        {
            if (_retention == value) return;
            _retention = value;
            WriteInt("Retention", (int)value);
            Notify();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public int MaxItems
    {
        get => _maxItems;
        set
        {
            var clamped = Math.Clamp(value, 20, 2000);
            if (_maxItems == clamped) return;
            _maxItems = clamped;
            WriteInt("MaxItems", clamped);
            Notify();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Whether choosing an item also presses Ctrl+V in the previous
    /// window. Off means "just put it on the clipboard".</summary>
    public bool AutoPaste
    {
        get => _autoPaste;
        set
        {
            if (_autoPaste == value) return;
            _autoPaste = value;
            WriteInt("AutoPaste", value ? 1 : 0);
            Notify();
        }
    }

    public bool LaunchAtLogin
    {
        get => _launchAtLogin;
        set
        {
            if (_launchAtLogin == value) return;
            if (!StartupRegistration.Set(value))
            {
                // Notify without changing the field, so the switch snaps back
                // instead of claiming something that did not happen.
                Notify();
                return;
            }
            _launchAtLogin = value;
            Notify();
        }
    }

    /// <summary>First-run hint, shown once.</summary>
    public bool DidShowWelcome
    {
        get => ReadInt("DidShowWelcome", 0) != 0;
        set => WriteInt("DidShowWelcome", value ? 1 : 0);
    }

    /// <summary>Set by --lang for testing; empty means "follow Windows".</summary>
    public string LanguageOverride
    {
        get => ReadString("Language", string.Empty);
        set => WriteString("Language", value);
    }

    private void Notify([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    // MARK: - Registry plumbing

    private static int ReadInt(string name, int fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(name) is int value ? value : fallback;
        }
        catch (Exception ex)
        {
            Log.Error($"could not read setting {name}", ex);
            return fallback;
        }
    }

    private static void WriteInt(string name, int value)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            key?.SetValue(name, value, RegistryValueKind.DWord);
        }
        catch (Exception ex)
        {
            Log.Error($"could not save setting {name}", ex);
        }
    }

    private static string ReadString(string name, string fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(name) as string ?? fallback;
        }
        catch (Exception ex)
        {
            Log.Error($"could not read setting {name}", ex);
            return fallback;
        }
    }

    private static void WriteString(string name, string value)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            key?.SetValue(name, value, RegistryValueKind.String);
        }
        catch (Exception ex)
        {
            Log.Error($"could not save setting {name}", ex);
        }
    }
}
