using Clipwell.Core;

namespace Clipwell.Core.Tests;

public class SearchTests
{
    [Fact]
    public void EmptyQueryReturnsTheStoreItself()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("a"));
        var state = new SearchState();
        Assert.Same(fx.Store.Items, state.Filtered(fx.Store));
    }

    [Fact]
    public void MatchesTextCaseInsensitively()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("Hello World"));
        fx.Store.Add(Make.Text("nope"));
        var state = new SearchState { Query = "hello" };
        var hit = Assert.Single(state.Filtered(fx.Store));
        Assert.Equal("Hello World", hit.Text);
    }

    [Fact]
    public void MatchesCustomNameAppNamePathAndKindLabel()
    {
        L.Use("en");
        using var fx = new StoreFixture();
        var named = Make.Text("payload");
        fx.Store.Add(named);
        fx.Store.Rename(named, "invoice");
        fx.Store.Add(ClipboardItem.Create(ClipboardItemKind.Text, text: "x", sourceAppName: "Notepad"));
        fx.Store.Add(Make.File(@"C:\docs\report.pdf"));

        Assert.Single(new SearchState { Query = "invoi" }.Filtered(fx.Store));
        Assert.Single(new SearchState { Query = "notepad" }.Filtered(fx.Store));
        Assert.Single(new SearchState { Query = "report.pdf" }.Filtered(fx.Store));
        Assert.Single(new SearchState { Query = "file" }.Filtered(fx.Store));       // kind label
    }

    [Fact]
    public void ResultsAreMemoizedUntilTheStoreChanges()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("alpha"));
        var state = new SearchState { Query = "alpha" };

        var first = state.Filtered(fx.Store);
        Assert.Same(first, state.Filtered(fx.Store));      // same query, same version

        fx.Store.Add(Make.Text("alphabet"));
        var second = state.Filtered(fx.Store);
        Assert.NotSame(first, second);
        Assert.Equal(2, second.Count);
    }

    [Fact]
    public void ClearingTheQueryDropsTheMemo()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("alpha"));
        var state = new SearchState { Query = "alpha" };
        Assert.Single(state.Filtered(fx.Store));

        state.Query = "";
        Assert.Same(fx.Store.Items, state.Filtered(fx.Store));
    }

    [Fact]
    public void SelectionIsTrackedByIdAcrossReordering()
    {
        using var fx = new StoreFixture();
        var first = Make.Text("first");
        fx.Store.Add(first);
        fx.Store.Add(Make.Text("second"));

        var state = new SearchState();
        state.SelectedId = first.Id;
        Assert.Equal("first", state.SelectedItem(fx.Store.Items)!.Text);

        fx.Store.Bump(first);       // reorders the list
        Assert.Equal("first", state.SelectedItem(fx.Store.Items)!.Text);
        Assert.Equal(0, state.SelectedIndex(fx.Store.Items));
    }

    [Fact]
    public void MoveClampsAtBothEnds()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("a"));
        fx.Store.Add(Make.Text("b"));
        var items = fx.Store.Items;
        var state = new SearchState();
        state.SelectFirst(items);

        state.Move(-1, items);
        Assert.Equal(0, state.SelectedIndex(items));
        state.Move(1, items);
        Assert.Equal(1, state.SelectedIndex(items));
        state.Move(5, items);
        Assert.Equal(1, state.SelectedIndex(items));
    }

    [Fact]
    public void EnsureValidSelectionFallsBackToTheFirstItem()
    {
        using var fx = new StoreFixture();
        fx.Store.Add(Make.Text("a"));
        var state = new SearchState { SelectedId = Guid.NewGuid() };
        state.EnsureValidSelection(fx.Store.Items);
        Assert.Equal(fx.Store.Items[0].Id, state.SelectedId);

        state.EnsureValidSelection(Array.Empty<ClipboardItem>());
        Assert.Null(state.SelectedId);
    }

    [Fact]
    public void SelectAfterRemovalStaysOnTheNeighbour()
    {
        using var fx = new StoreFixture();
        foreach (var name in new[] { "c", "b", "a" }) fx.Store.Add(Make.Text(name));  // a, b, c
        var state = new SearchState();
        var middle = fx.Store.Items[1];
        state.SelectedId = middle.Id;
        var index = 1;

        fx.Store.Delete(middle);
        state.SelectAfterRemoval(index, fx.Store.Items);

        Assert.Equal(fx.Store.Items[1].Id, state.SelectedId);   // the card that slid up

        // Deleting the last card selects the new last one.
        var last = fx.Store.Items[^1];
        state.SelectedId = last.Id;
        var lastIndex = fx.Store.Items.Count - 1;
        fx.Store.Delete(last);
        state.SelectAfterRemoval(lastIndex, fx.Store.Items);
        Assert.Equal(fx.Store.Items[^1].Id, state.SelectedId);
    }

    [Fact]
    public void ResetClearsQueryAndFocus()
    {
        var state = new SearchState { Query = "x", Focus = SearchState.FocusTarget.Search };
        state.Reset();
        Assert.Equal(string.Empty, state.Query);
        Assert.Equal(SearchState.FocusTarget.List, state.Focus);
    }
}
