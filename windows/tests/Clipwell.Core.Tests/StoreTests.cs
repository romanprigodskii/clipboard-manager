using System.Text.Json;
using Clipwell.Core;

namespace Clipwell.Core.Tests;

public class StoreTests
{
    [Fact]
    public void AddPutsTheNewestItemFirst()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("one"));
        fx.Store.Add(Make.Text("two"));
        Assert.Equal(new[] { "two", "one" }, fx.Store.Items.Select(i => i.Text));
    }

    [Fact]
    public void AddDeduplicatesAndInheritsPinAndName()
    {
        using var fx = new StoreFixture();
        var first = Make.Text("hello");
        fx.Store.Add(first);
        fx.Store.TogglePin(first);
        fx.Store.Rename(first, "greeting");
        fx.Store.Add(Make.Text("filler"));

        fx.Store.Add(Make.Text("hello"));

        Assert.Equal(2, fx.Store.Items.Count);
        var hello = Assert.Single(fx.Store.Items.Where(i => i.Text == "hello"));
        Assert.True(hello.Pinned);
        Assert.Equal("greeting", hello.CustomName);
    }

    [Fact]
    public void PinnedItemsSortAboveEverythingElse()
    {
        using var fx = new StoreFixture();
        var old = Make.Text("old", DateTimeOffset.Now.AddHours(-5));
        fx.Store.Add(old);
        fx.Store.Add(Make.Text("new"));
        fx.Store.TogglePin(old);
        Assert.Equal(new[] { "old", "new" }, fx.Store.Items.Select(i => i.Text));
    }

    [Fact]
    public void BumpMovesAUsedItemBackToTheTop()
    {
        using var fx = new StoreFixture();
        var first = Make.Text("first");
        fx.Store.Add(first);
        fx.Store.Add(Make.Text("second"));
        Assert.Equal("second", fx.Store.Items[0].Text);

        fx.Store.Bump(first);
        Assert.Equal("first", fx.Store.Items[0].Text);
    }

    [Fact]
    public void DeleteRemovesTheItemAndItsImageFile()
    {
        using var fx = new StoreFixture();
        fx.Store.AddImage(new byte[] { 1, 2, 3 }, null, null);
        fx.Drain();
        var item = Assert.Single(fx.Store.Items);
        var path = fx.Store.ImagePath(item)!;
        Assert.True(File.Exists(path));

        var evicted = new List<string>();
        fx.Store.ImageFileRemoved += name => evicted.Add(name);

        fx.Store.Delete(item);
        fx.Store.Flush();

        Assert.Empty(fx.Store.Items);
        Assert.False(File.Exists(path));
        Assert.Equal(new[] { item.ImageFileName }, evicted);
    }

    [Fact]
    public void UpdateTextReclassifiesAndMergesADuplicate()
    {
        using var fx = new StoreFixture();
        var link = ClipboardItem.Create(ClipboardItemKind.Link, text: "https://example.com");
        fx.Store.Add(link);
        fx.Store.TogglePin(link);
        var draft = Make.Text("draft");
        fx.Store.Add(draft);

        fx.Store.UpdateText(draft, "https://example.com");

        var merged = Assert.Single(fx.Store.Items);
        Assert.Equal(ClipboardItemKind.Link, merged.Kind);
        Assert.True(merged.Pinned);            // the pin survives the merge
        Assert.Equal(draft.Id, merged.Id);
    }

    [Fact]
    public void RenameTrimsAndClears()
    {
        using var fx = new StoreFixture();
        var item = Make.Text("x");
        fx.Store.Add(item);
        fx.Store.Rename(item, "  name  ");
        Assert.Equal("name", fx.Store.Items[0].CustomName);
        fx.Store.Rename(item, "   ");
        Assert.Null(fx.Store.Items[0].CustomName);
    }

    [Fact]
    public void ClearAllKeepsPinnedItems()
    {
        using var fx = new StoreFixture();
        var pinned = Make.Text("keep");
        fx.Store.Add(pinned);
        fx.Store.TogglePin(pinned);
        fx.Store.Add(Make.Text("drop"));

        fx.Store.ClearAll();

        Assert.Equal(new[] { "keep" }, fx.Store.Items.Select(i => i.Text));
    }

    [Fact]
    public void RetentionPrunesExpiredButNeverPinnedItems()
    {
        using var fx = new StoreFixture();
        fx.Settings.Retention = Retention.OneDay;
        var stale = Make.Text("stale", DateTimeOffset.Now.AddDays(-3));
        var stalePinned = Make.Text("stale-pinned", DateTimeOffset.Now.AddDays(-3), pinned: true);
        fx.Store.Add(stale);
        fx.Store.Add(stalePinned);
        fx.Store.Add(Make.Text("fresh"));

        fx.Store.Prune();

        Assert.Equal(new[] { "stale-pinned", "fresh" }, fx.Store.Items.Select(i => i.Text));
    }

    [Fact]
    public void ChangingRetentionPrunesImmediately()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("stale", DateTimeOffset.Now.AddDays(-2)));
        Assert.Single(fx.Store.Items);

        fx.Settings.Retention = Retention.OneDay;   // fires IStoreSettings.Changed

        Assert.Empty(fx.Store.Items);
    }

    [Fact]
    public void ItemCapDropsTheOldestUnpinnedItems()
    {
        using var fx = new StoreFixture();
        fx.Settings.MaxItems = 3;
        var pinned = Make.Text("pinned", DateTimeOffset.Now.AddHours(-10));
        fx.Store.Add(pinned);
        fx.Store.TogglePin(pinned);
        for (var i = 0; i < 6; i++) fx.Store.Add(Make.Text($"item{i}", DateTimeOffset.Now.AddMinutes(-i)));

        Assert.Equal(4, fx.Store.Items.Count);                       // 3 + the pinned one
        Assert.Contains("pinned", fx.Store.Items.Select(i => i.Text));
        Assert.Equal(new[] { "item0", "item1", "item2" },
                     fx.Store.Items.Where(i => !i.Pinned).Select(i => i.Text));
    }

    [Fact]
    public void HistorySurvivesARelaunch()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("persisted"));
        var pinned = Make.Text("pinned");
        fx.Store.Add(pinned);
        fx.Store.TogglePin(pinned);

        var reopened = fx.Reopen();

        Assert.Equal(2, reopened.Items.Count);
        Assert.Equal("pinned", reopened.Items[0].Text);
        Assert.True(reopened.Items[0].Pinned);
        Assert.Equal("persisted", reopened.Items[1].Text);
    }

    [Fact]
    public void DerivedPreviewFieldsAreRebuiltForOldFiles()
    {
        using var fx = new StoreFixture();
        var stamp = DateTimeOffset.Now.ToString("o");
        var json = $$"""
        [{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","kind":"text","createdAt":"{{stamp}}",
          "pinned":false,"text":"hello world"}]
        """;
        File.WriteAllText(Path.Combine(fx.Root, "items.json"), json);

        var reopened = fx.ReopenFromDisk();

        var item = Assert.Single(reopened.Items);
        Assert.Equal("hello world", item.Preview);
        Assert.Equal(11, item.CharacterCount);
    }

    [Fact]
    public void ACorruptHistoryIsBackedUpNotDeleted()
    {
        using var fx = new StoreFixture();
        File.WriteAllText(Path.Combine(fx.Root, "items.json"), "{ this is not json");

        var reopened = fx.ReopenFromDisk();

        Assert.Empty(reopened.Items);
        Assert.True(File.Exists(Path.Combine(fx.Root, "items.json.corrupt")));
    }

    [Fact]
    public void ImageItemsWithAMissingFileAreDroppedOnLoad()
    {
        using var fx = new StoreFixture();
        fx.Store.AddImage(new byte[] { 9 }, null, null);
        fx.Drain();
        var item = Assert.Single(fx.Store.Items);
        File.Delete(fx.Store.ImagePath(item)!);   // simulate a crash between the two writes

        var reopened = fx.Reopen();

        Assert.Empty(reopened.Items);
    }

    [Fact]
    public void OrphanImagesAreSweptOnLaunch()
    {
        using var fx = new StoreFixture();
        var orphan = Path.Combine(fx.Store.ImagesDirectory, "orphan.png");
        File.WriteAllBytes(orphan, new byte[] { 1 });

        fx.Reopen().Flush();

        Assert.False(File.Exists(orphan));
    }

    [Fact]
    public void AddImageFallsBackToRawBytesWhenEncodingFails()
    {
        var encoder = new PassthroughEncoder { Succeed = false };
        using var fx = new StoreFixture(encoder: encoder);
        fx.Store.AddImage(new byte[] { 7, 7, 7 }, "app.exe", "App");
        fx.Drain();

        var item = Assert.Single(fx.Store.Items);
        Assert.Equal(new byte[] { 7, 7, 7 }, File.ReadAllBytes(fx.Store.ImagePath(item)!));
        Assert.Equal("app.exe", item.SourceAppId);
    }

    [Fact]
    public void PersistedJsonUsesTheSameShapeAsTheMacBuild()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(ClipboardItem.Create(ClipboardItemKind.Link, text: "https://example.com",
                                          sourceAppId: "chrome.exe", sourceAppName: "Chrome"));
        fx.Store.Flush();

        using var doc = JsonDocument.Parse(File.ReadAllText(fx.Store.ItemsFile));
        var first = doc.RootElement[0];
        Assert.Equal("link", first.GetProperty("kind").GetString());
        Assert.Equal("chrome.exe", first.GetProperty("sourceBundleID").GetString());
        Assert.Equal("Chrome", first.GetProperty("sourceAppName").GetString());
        Assert.True(first.TryGetProperty("textPreview", out _));
        Assert.False(first.TryGetProperty("customName", out _));   // nulls are omitted
    }

    [Fact]
    public void VersionChangesOnEveryMutation()
    {
        using var fx = new StoreFixture();
        var before = fx.Store.Version;
        fx.Store.Add(Make.Text("a"));
        Assert.NotEqual(before, fx.Store.Version);
    }

    [Fact]
    public void ChangedFiresOnMutations()
    {
        using var fx = new StoreFixture();
        var count = 0;
        fx.Store.Changed += () => count++;
        fx.Store.Add(Make.Text("a"));
        fx.Store.Add(Make.Text("b"));
        Assert.Equal(2, count);
    }
}
