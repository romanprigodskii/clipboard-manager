using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Clipwell.Core;

/// <summary>
/// Tiny string table. The macOS build uses .lproj bundles; here the same keys
/// live in two embedded JSON files so the UI text stays in lockstep with it.
/// Placeholders use .NET formatting ({0}) instead of %@ / %d.
/// </summary>
public static class L
{
    private static Dictionary<string, string> _strings = new();
    private static readonly object Gate = new();

    /// <summary>Two-letter code of the active language ("ru" or "en").</summary>
    public static string Language { get; private set; } = string.Empty;

    static L() => Use(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    /// <summary>Switch language. Anything but "ru" falls back to English.</summary>
    public static void Use(string twoLetterLanguage)
    {
        var lang = string.Equals(twoLetterLanguage, "ru", StringComparison.OrdinalIgnoreCase)
            ? "ru" : "en";
        lock (Gate)
        {
            if (Language == lang && _strings.Count > 0) return;
            _strings = Load(lang);
            Language = lang;
        }
    }

    public static bool IsRussian => Language == "ru";

    public static string Get(string key)
    {
        lock (Gate)
        {
            // Falling back to the key keeps a missing string visible instead of
            // rendering an empty label.
            return _strings.TryGetValue(key, out var value) ? value : key;
        }
    }

    public static string Format(string key, params object?[] args)
    {
        var format = Get(key);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, format, args);
        }
        catch (FormatException)
        {
            return format;
        }
    }

    private static Dictionary<string, string> Load(string lang)
    {
        var name = $"Clipwell.Core.Strings.strings.{lang}.json";
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(name);
        if (stream is null) return new Dictionary<string, string>();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
                   ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }
}

public static class KindLabels
{
    public static string Label(this ClipboardItemKind kind) => kind switch
    {
        ClipboardItemKind.Text => L.Get("kind.text"),
        ClipboardItemKind.Link => L.Get("kind.link"),
        ClipboardItemKind.Image => L.Get("kind.image"),
        ClipboardItemKind.File => L.Get("kind.file"),
        ClipboardItemKind.Color => L.Get("kind.color"),
        _ => L.Get("kind.text"),
    };
}
