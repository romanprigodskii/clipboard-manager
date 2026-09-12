using Clipwell.Core;

namespace Clipwell.Core.Tests;

public class TextFormattingTests
{
    [Theory]
    [InlineData(1, "1 символ")]
    [InlineData(2, "2 символа")]
    [InlineData(5, "5 символов")]
    [InlineData(11, "11 символов")]
    [InlineData(21, "21 символ")]
    [InlineData(112, "112 символов")]
    public void RussianCharacterFormsAreCorrect(int count, string expected)
    {
        L.Use("ru");
        Assert.Equal(expected, Plural.Characters(count));
    }

    [Theory]
    [InlineData(1, "1 character")]
    [InlineData(3, "3 characters")]
    public void EnglishCharacterFormsAreCorrect(int count, string expected)
    {
        L.Use("en");
        Assert.Equal(expected, Plural.Characters(count));
    }

    [Fact]
    public void ResultsAreLocalised()
    {
        L.Use("ru");
        Assert.Equal("2 результата", Plural.Results(2));
        L.Use("en");
        Assert.Equal("2 results", Plural.Results(2));
    }

    [Fact]
    public void RelativeTimeBucketsEnglish()
    {
        L.Use("en");
        var now = DateTimeOffset.Parse("2026-09-12T12:00:00Z");
        Assert.Equal("just now", RelativeTime.String(now.AddSeconds(-2), now));
        Assert.Equal("30 seconds ago", RelativeTime.String(now.AddSeconds(-30), now));
        Assert.Equal("1 minute ago", RelativeTime.String(now.AddMinutes(-1), now));
        Assert.Equal("5 minutes ago", RelativeTime.String(now.AddMinutes(-5), now));
        Assert.Equal("2 hours ago", RelativeTime.String(now.AddHours(-2), now));
        Assert.Equal("3 days ago", RelativeTime.String(now.AddDays(-3), now));
        Assert.Equal("2 weeks ago", RelativeTime.String(now.AddDays(-14), now));
        Assert.Equal("2 months ago", RelativeTime.String(now.AddDays(-70), now));
        Assert.Equal("2 years ago", RelativeTime.String(now.AddDays(-800), now));
    }

    [Fact]
    public void RelativeTimeBucketsRussian()
    {
        L.Use("ru");
        var now = DateTimeOffset.Parse("2026-09-12T12:00:00Z");
        Assert.Equal("только что", RelativeTime.String(now.AddSeconds(-1), now));
        Assert.Equal("1 минуту назад", RelativeTime.String(now.AddMinutes(-1), now));
        Assert.Equal("2 минуты назад", RelativeTime.String(now.AddMinutes(-2), now));
        Assert.Equal("5 минут назад", RelativeTime.String(now.AddMinutes(-5), now));
        Assert.Equal("1 час назад", RelativeTime.String(now.AddHours(-1), now));
        Assert.Equal("3 дня назад", RelativeTime.String(now.AddDays(-3), now));
    }

    [Fact]
    public void AFutureTimestampReadsAsJustNow()
    {
        L.Use("en");
        var now = DateTimeOffset.Parse("2026-09-12T12:00:00Z");
        Assert.Equal("just now", RelativeTime.String(now.AddMinutes(5), now));
    }
}
