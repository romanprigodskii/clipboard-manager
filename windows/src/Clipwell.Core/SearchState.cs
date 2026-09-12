namespace Clipwell.Core;

/// <summary>
/// Transient UI state for the bar: the current selection and search query.
/// Selection is tracked by item <b>id</b> (not position) so it stays correct
/// when the list reorders — e.g. when a used item is bumped to the top.
/// </summary>
public sealed class SearchState
{
    /// <summary>
    /// Where keystrokes that mean two different things go. Backspace deletes the
    /// selected card while the list has focus, and edits the query while the
    /// user is typing a search — so erasing a typo never wipes an item.
    /// Typing a character focuses the search; an arrow key focuses the list.
    /// </summary>
    public enum FocusTarget
    {
        List,
        Search,
    }

    private string _query = string.Empty;
    private int _cachedVersion = -1;
    private string _cachedQuery = string.Empty;
    private List<ClipboardItem>? _cachedResult;

    public string Query
    {
        get => _query;
        set => _query = value ?? string.Empty;
    }

    public Guid? SelectedId { get; set; }

    public FocusTarget Focus { get; set; } = FocusTarget.List;

    public bool IsSearching => _query.Trim().Length > 0;

    /// <summary>
    /// The visible items. The bar recomputes this several times per keystroke
    /// (layout, result count, key handling), so the result is memoized on the
    /// store version plus the query.
    /// </summary>
    public IReadOnlyList<ClipboardItem> Filtered(ClipboardStore store)
    {
        var query = _query.Trim();
        if (query.Length == 0)
        {
            // Drop the memo when not searching — a stale snapshot would pin
            // deleted items (and their large payloads) in memory.
            _cachedResult = null;
            _cachedQuery = string.Empty;
            _cachedVersion = -1;
            return store.Items;
        }

        if (_cachedResult is not null && _cachedVersion == store.Version && _cachedQuery == query)
        {
            return _cachedResult;
        }

        var result = new List<ClipboardItem>();
        foreach (var item in store.Items)
        {
            if (Matches(item, query)) result.Add(item);
        }

        _cachedResult = result;
        _cachedQuery = query;
        _cachedVersion = store.Version;
        return result;
    }

    /// <summary>
    /// Case-insensitive match via IndexOf, which scans in place —
    /// ToLower().Contains() allocated a full copy of every payload (a browser
    /// copy can be megabytes) on every keystroke.
    /// </summary>
    private static bool Matches(ClipboardItem item, string query)
    {
        if (Has(item.Text, query)) return true;
        if (Has(item.CustomName, query)) return true;
        if (Has(item.SourceAppName, query)) return true;
        if (item.FilePaths is not null)
        {
            foreach (var path in item.FilePaths)
            {
                if (Has(path, query)) return true;
            }
        }
        return Has(item.Kind.Label(), query);
    }

    private static bool Has(string? haystack, string needle) =>
        haystack is not null && haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

    // MARK: - Selection (by id)

    public int SelectedIndex(IReadOnlyList<ClipboardItem> items)
    {
        if (SelectedId is null) return 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Id == SelectedId) return i;
        }
        return 0;
    }

    public ClipboardItem? SelectedItem(IReadOnlyList<ClipboardItem> items)
    {
        if (items.Count == 0) return null;
        if (SelectedId is null) return items[0];
        foreach (var item in items)
        {
            if (item.Id == SelectedId) return item;
        }
        return items[0];
    }

    public void SelectFirst(IReadOnlyList<ClipboardItem> items) =>
        SelectedId = items.Count > 0 ? items[0].Id : null;

    /// <summary>If the current selection no longer exists, fall back to the first item.</summary>
    public void EnsureValidSelection(IReadOnlyList<ClipboardItem> items)
    {
        if (items.Count == 0)
        {
            SelectedId = null;
            return;
        }
        if (SelectedId is not null && items.Any(i => i.Id == SelectedId)) return;
        SelectedId = items[0].Id;
    }

    public void Move(int delta, IReadOnlyList<ClipboardItem> items)
    {
        if (items.Count == 0) return;
        var next = Math.Min(Math.Max(0, SelectedIndex(items) + delta), items.Count - 1);
        SelectedId = items[next].Id;
    }

    /// <summary>
    /// Selection after the item at <paramref name="index"/> was removed: the
    /// card that slid into its place (or the new last one). Keeps a held-down
    /// Backspace deleting straight down the row instead of jumping back to the
    /// first card every time.
    /// </summary>
    public void SelectAfterRemoval(int index, IReadOnlyList<ClipboardItem> items)
    {
        if (items.Count == 0)
        {
            SelectedId = null;
            return;
        }
        SelectedId = items[Math.Min(Math.Max(0, index), items.Count - 1)].Id;
    }

    public void Reset()
    {
        Query = string.Empty;
        Focus = FocusTarget.List;
        _cachedResult = null;
        _cachedQuery = string.Empty;
        _cachedVersion = -1;
    }
}
