using Clipwell.Core;

namespace Clipwell.Core.Tests;

public class ItemTests
{
    [Theory]
    [InlineData("https://example.com", ClipboardItemKind.Link)]
    [InlineData("http://example.com/a?b=1", ClipboardItemKind.Link)]
    [InlineData("  https://example.com  ", ClipboardItemKind.Link)]
    [InlineData("https://example.com and more", ClipboardItemKind.Text)]
    [InlineData("ftp://example.com", ClipboardItemKind.Text)]
    [InlineData("C:\\Users\\me\\file.txt", ClipboardItemKind.Text)]
    [InlineData("just text", ClipboardItemKind.Text)]
    [InlineData("", ClipboardItemKind.Text)]
    public void ClassifiesLinksLikeTheMacBuild(string input, ClipboardItemKind expected) =>
        Assert.Equal(expected, ClipboardItem.ClassifyText(input));

    [Fact]
    public void PreviewIsCappedAtSevenHundredCharacters()
    {
        var item = Make.Text(new string('x', 5000));
        Assert.Equal(700, item.Preview.Length);
        Assert.Equal(5000, item.CharacterCount);
    }

    [Fact]
    public void PreviewIsCappedAtNineLines()
    {
        var item = Make.Text(string.Join("\n", Enumerable.Range(1, 40).Select(i => $"line {i}")));
        Assert.Equal(9, item.Preview.Split('\n').Length);
        Assert.StartsWith("line 1", item.Preview);
        Assert.EndsWith("line 9", item.Preview);
    }

    [Fact]
    public void PreviewNormalisesWindowsLineEndings()
    {
        var item = Make.Text("a\r\nb\rc");
        Assert.Equal("a\nb\nc", item.Preview);
        Assert.Equal("a\r\nb\rc", item.Text);   // payload is untouched
    }

    [Fact]
    public void ContentMatchingIgnoresIdAndTimestamp()
    {
        var a = Make.Text("hello");
        var b = Make.Text("hello");
        Assert.True(a.MatchesContent(b));
        Assert.False(a.MatchesContent(Make.Text("HELLO")));
    }

    [Fact]
    public void ImagesNeverMatchEachOther()
    {
        var a = ClipboardItem.Create(ClipboardItemKind.Image, imageFileName: "x.png");
        var b = ClipboardItem.Create(ClipboardItemKind.Image, imageFileName: "x.png");
        Assert.False(a.MatchesContent(b));
    }

    [Fact]
    public void FileItemsMatchCaseInsensitivelyLikeWindowsPaths()
    {
        Assert.True(Make.File(@"C:\A\b.txt").MatchesContent(Make.File(@"c:\a\B.TXT")));
        Assert.False(Make.File(@"C:\a.txt").MatchesContent(Make.File(@"C:\a.txt", @"C:\b.txt")));
    }

    [Fact]
    public void RefreshTextDerivativesTracksAnEdit()
    {
        var item = Make.Text("short");
        item.Text = new string('y', 900);
        item.RefreshTextDerivatives();
        Assert.Equal(900, item.CharacterCount);
        Assert.Equal(700, item.Preview.Length);
    }

    [Fact]
    public void CloneDoesNotShareState()
    {
        var item = Make.Text("a");
        var copy = item.Clone();
        copy.Text = "b";
        Assert.Equal("a", item.Text);
        Assert.Equal(item.Id, copy.Id);
    }

    [Fact]
    public void LinkHostIsExtractedForTheCardFooter()
    {
        var item = ClipboardItem.Create(ClipboardItemKind.Link, text: "https://sub.example.com/x");
        Assert.Equal("sub.example.com", item.LinkHost());
    }
}
