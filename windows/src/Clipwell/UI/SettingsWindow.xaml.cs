using System.Diagnostics;
using System.Reflection;
using System.Windows;
using Clipwell.Core;
using Clipwell.Interop;
using Clipwell.Settings;

namespace Clipwell.UI;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly Action _onClearHistory;
    private readonly string _dataFolder;

    internal SettingsWindow(string dataFolder, Action onClearHistory)
    {
        _dataFolder = dataFolder;
        _onClearHistory = onClearHistory;

        InitializeComponent();

        Title = Str.SettingsTitle;
        // Items first: a SelectedValue binding evaluated against an empty list
        // resolves to nothing and can push a null back at the setting.
        RetentionBox.ItemsSource = RetentionExtensions.All
            .Select(retention => new RetentionOption(retention, retention.Title()))
            .ToList();
        DataContext = _settings;
        RetentionBox.SelectedValue = _settings.Retention;

        AppIcon.Source = WindowSupport.LoadAppIcon();
        VersionText.Text = $"Clipwell {Version()}";
    }

    /// <summary>One entry of the retention picker.</summary>
    public sealed record RetentionOption(Retention Value, string Title);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowSupport.Prepare(this);
        // The window is reused (hidden, not destroyed), so a theme switch while
        // it is closed still has to reach its title bar.
        Theme.Changed += ApplyTitleBarTheme;
    }

    private void ApplyTitleBarTheme()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero) Backdrop.UseDarkTitleBar(handle, Theme.IsDark);
    }

    /// <summary>Hide rather than destroy, so the window keeps its state and can
    /// be reopened instantly.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
        base.OnClosing(e);
    }

    private static string Version()
    {
        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? string.Empty;
        // Strip the "+commit" suffix the SDK appends.
        var plus = version.IndexOf('+');
        return plus > 0 ? version.Substring(0, plus) : version;
    }

    private void OnFewerItems(object sender, RoutedEventArgs e) => _settings.MaxItems -= 20;

    private void OnMoreItems(object sender, RoutedEventArgs e) => _settings.MaxItems += 20;

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_dataFolder);
            // Explorer, not ShellExecute on the folder string: this is the
            // documented way and it focuses an already-open window.
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_dataFolder}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Log.Error("could not open the data folder", ex);
        }
    }

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        // The Mac build clears without asking; on Windows there is no undo
        // affordance anywhere near this button, so confirm once.
        if (!AlertWindow.Show(L.Get("s.clear.confirm.title"), L.Get("s.clear.confirm.body"),
                              L.Get("btn.clear"), L.Get("btn.cancel")))
        {
            return;
        }
        _onClearHistory();
    }
}
