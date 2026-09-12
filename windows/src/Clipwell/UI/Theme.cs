using System.Windows;
using System.Windows.Media;
using Clipwell.Interop;

namespace Clipwell.UI;

/// <summary>
/// Light/dark palette plus the system accent colour, applied to
/// Application.Resources so every window follows the system theme live.
/// </summary>
internal static class Theme
{
    private static ResourceDictionary? _current;

    public static bool IsDark { get; private set; }

    /// <summary>Raised after the palette changed, so open windows can re-apply
    /// the things that are not resources (the window backdrop, mainly).</summary>
    public static event Action? Changed;

    public static void Apply(bool? forceDark = null)
    {
        var app = Application.Current;
        if (app is null) return;

        var dark = forceDark ?? SystemTheme.IsDark();
        var source = new Uri(dark ? "/Themes/Dark.xaml" : "/Themes/Light.xaml", UriKind.Relative);
        var dictionary = (ResourceDictionary)Application.LoadComponent(source);

        if (_current is not null) app.Resources.MergedDictionaries.Remove(_current);
        // Insert first so Shared.xaml (styles) can reference these brushes.
        app.Resources.MergedDictionaries.Insert(0, dictionary);
        _current = dictionary;
        IsDark = dark;

        ApplyAccent(SystemTheme.Accent());
        Changed?.Invoke();
    }

    /// <summary>
    /// The accent lives in Application.Resources itself rather than in the
    /// merged palette: entries there win over merged dictionaries, so a system
    /// accent change does not need the palette rebuilt.
    /// </summary>
    private static void ApplyAccent(Color accent)
    {
        var app = Application.Current;
        if (app is null) return;

        var brush = new SolidColorBrush(accent);
        brush.Freeze();
        app.Resources["Accent.Brush"] = brush;

        var soft = new SolidColorBrush(Color.FromArgb(0x2A, accent.R, accent.G, accent.B));
        soft.Freeze();
        app.Resources["Accent.Soft"] = soft;

        var outline = new SolidColorBrush(Color.FromArgb(0x8C, accent.R, accent.G, accent.B));
        outline.Freeze();
        app.Resources["Accent.Outline"] = outline;
    }
}
