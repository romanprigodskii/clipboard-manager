using System.Reflection;
using System.Text.Json;
using Clipwell.Core;

namespace Clipwell.Core.Tests;

public class LocalizationTests
{
    private static Dictionary<string, string> Embedded(string lang)
    {
        var asm = typeof(L).Assembly;
        using var stream = asm.GetManifestResourceStream($"Clipwell.Core.Strings.strings.{lang}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    [Fact]
    public void BothLanguagesDefineTheSameKeys()
    {
        var en = Embedded("en");
        var ru = Embedded("ru");
        Assert.Equal(en.Keys.OrderBy(k => k), ru.Keys.OrderBy(k => k));
        Assert.All(en.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
        Assert.All(ru.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
    }

    [Fact]
    public void PlaceholderCountsMatchBetweenLanguages()
    {
        var en = Embedded("en");
        var ru = Embedded("ru");
        foreach (var (key, value) in en)
        {
            // A missing {0} in one language would throw or silently drop data
            // at runtime, so keep the shapes identical.
            Assert.Equal(Placeholders(value), Placeholders(ru[key]));
        }
    }

    private static int Placeholders(string s)
    {
        var count = 0;
        for (var i = 0; i < s.Length - 1; i++)
        {
            if (s[i] == '{' && char.IsDigit(s[i + 1])) count++;
        }
        return count;
    }

    [Fact]
    public void SwitchingLanguageChangesLookups()
    {
        L.Use("ru");
        Assert.True(L.IsRussian);
        Assert.Equal("Текст", ClipboardItemKind.Text.Label());

        L.Use("en");
        Assert.False(L.IsRussian);
        Assert.Equal("Text", ClipboardItemKind.Text.Label());
    }

    [Fact]
    public void UnknownLanguagesFallBackToEnglish()
    {
        L.Use("fr");
        Assert.Equal("en", L.Language);
    }

    [Fact]
    public void MissingKeysReturnTheKey() => Assert.Equal("nope.nope", L.Get("nope.nope"));

    [Fact]
    public void FormatFillsPlaceholders()
    {
        L.Use("en");
        Assert.Equal("Paste into Notepad", L.Format("ctx.paste_into", "Notepad"));
        Assert.Equal("Showing the first 10 of 20 characters", L.Format("preview.truncated", 10, 20));
    }

    [Fact]
    public void RetentionTitlesAreLocalised()
    {
        L.Use("ru");
        Assert.Equal("Всегда", Retention.Forever.Title());
        L.Use("en");
        Assert.Equal("7 days", Retention.SevenDays.Title());
    }

    [Fact]
    public void RetentionMaxAgeMatchesItsName()
    {
        Assert.Null(Retention.Forever.MaxAge());
        Assert.Equal(TimeSpan.FromDays(14), Retention.TwoWeeks.MaxAge());
        Assert.Equal(5, RetentionExtensions.All.Length);
    }
}
