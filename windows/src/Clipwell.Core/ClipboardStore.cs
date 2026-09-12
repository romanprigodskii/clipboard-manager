using System.Text.Json;
using System.Text.Json.Serialization;

namespace Clipwell.Core;

/// <summary>
/// The single source of truth for clipboard history. Persists to disk and
/// enforces the retention policy. Owned by one thread (the UI thread in the
/// app, the test thread in tests); all disk work happens on a serial
/// background queue.
/// </summary>
public sealed class ClipboardStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true) },
    };

    private readonly List<ClipboardItem> _items = new();
    private readonly IStoreSettings _settings;
    private readonly IImageEncoder _imageEncoder;
    private readonly Action<Action> _postToOwner;
    private readonly Action<string>? _log;
    private readonly SerialQueue _io;

    private CancellationTokenSource? _pendingSave;

    public ClipboardStore(string baseDirectory,
                          IStoreSettings settings,
                          IImageEncoder imageEncoder,
                          Action<Action> postToOwner,
                          Action<string>? log = null)
    {
        BaseDirectory = baseDirectory;
        ImagesDirectory = Path.Combine(baseDirectory, "images");
        _settings = settings;
        _imageEncoder = imageEncoder;
        _postToOwner = postToOwner;
        _log = log;
        _io = new SerialQueue(log);

        Directory.CreateDirectory(ImagesDirectory);
        Load();
        Prune();
        SweepOrphanImages();

        // Apply a changed retention / item cap immediately.
        _settings.Changed += (_, _) => Prune();
    }

    public string BaseDirectory { get; }
    public string ImagesDirectory { get; }
    public string ItemsFile => Path.Combine(BaseDirectory, "items.json");

    /// <summary>Milliseconds to coalesce writes. Mutations come in bursts (add +
    /// prune, bump + reorder) and encoding a large history is slow.</summary>
    public int SaveDebounceMs { get; set; } = 250;

    public IReadOnlyList<ClipboardItem> Items => _items;

    /// <summary>Bumped on every mutation. Cheap memoization key for the search
    /// filter, which would otherwise compare whole payload lists.</summary>
    public int Version { get; private set; }

    /// <summary>Raised after any mutation, on the owner thread.</summary>
    public event Action? Changed;

    /// <summary>Raised when an image file is removed, so caches can evict it.</summary>
    public event Action<string>? ImageFileRemoved;

    // MARK: - Persistence

    private void Load()
    {
        // A missing file is a legitimately-empty history.
        if (!File.Exists(ItemsFile)) return;
        try
        {
            using (var stream = File.OpenRead(ItemsFile))
            {
                var loaded = JsonSerializer.Deserialize<List<ClipboardItem>>(stream, JsonOptions);
                if (loaded is not null) _items.AddRange(loaded);
            }

            // Items persisted before preview/count caching existed lack the
            // derived fields — fill them once so renders stay O(1).
            foreach (var item in _items)
            {
                if (item.Text is not null && (item.CharCount is null || item.TextPreview is null))
                {
                    item.RefreshTextDerivatives();
                }
            }

            // Heal crash inconsistencies: deletes unlink image files right away
            // while the history write is debounced, so a hard kill can resurrect
            // items whose file is gone — dead cards forever.
            _items.RemoveAll(item => item.Kind == ClipboardItemKind.Image
                && (item.ImageFileName is null
                    || !File.Exists(Path.Combine(ImagesDirectory, item.ImageFileName))));

            Resort();
        }
        catch (Exception ex)
        {
            // Don't silently destroy a corrupt file — back it up so the data
            // (and any orphaned images) remain diagnosable.
            _log?.Invoke($"failed to load history ({ex.Message}); backing up the corrupt file.");
            _items.Clear();
            try
            {
                var backup = Path.Combine(BaseDirectory, "items.json.corrupt");
                File.Delete(backup);
                File.Move(ItemsFile, backup);
            }
            catch (Exception moveEx)
            {
                _log?.Invoke($"could not back up the corrupt history: {moveEx.Message}");
            }
        }
    }

    /// <summary>Remove image files that no item references (left behind by a
    /// corrupt load or an interrupted write).</summary>
    private void SweepOrphanImages()
    {
        var referenced = new HashSet<string>(
            _items.Where(i => i.ImageFileName is not null).Select(i => i.ImageFileName!),
            StringComparer.OrdinalIgnoreCase);
        string[] files;
        try
        {
            files = Directory.GetFiles(ImagesDirectory);
        }
        catch (Exception ex)
        {
            _log?.Invoke($"could not list the images folder: {ex.Message}");
            return;
        }
        foreach (var file in files)
        {
            if (referenced.Contains(Path.GetFileName(file))) continue;
            _ = _io.Enqueue(() => TryDelete(file));
        }
    }

    /// <summary>Debounced, off-thread persistence. Snapshot now, encode and
    /// write later on the serial IO queue.</summary>
    private void Save()
    {
        _pendingSave?.Cancel();
        var cts = new CancellationTokenSource();
        _pendingSave = cts;

        // Clone: the items are reference types, so a mutation on the owner
        // thread must not bleed into the snapshot being encoded.
        var snapshot = _items.Select(i => i.Clone()).ToList();
        var path = ItemsFile;
        var delay = SaveDebounceMs;

        _ = Task.Run(async () =>
        {
            try
            {
                if (delay > 0) await Task.Delay(delay, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (cts.IsCancellationRequested) return;
            _ = _io.Enqueue(() => Write(snapshot, path, _log));
        });
    }

    /// <summary>Synchronous flush for app exit — a debounced save pending at
    /// quit must not be lost.</summary>
    public void Flush()
    {
        _pendingSave?.Cancel();
        _pendingSave = null;
        var snapshot = _items.Select(i => i.Clone()).ToList();
        var path = ItemsFile;
        _ = _io.Enqueue(() => Write(snapshot, path, _log));
        _io.Drain();
    }

    private static void Write(List<ClipboardItem> items, string path, Action<string>? log)
    {
        var tmp = path + ".tmp";
        // Windows file locking is opportunistic — a backup agent or an
        // antivirus scanner can hold the file for a moment — so retry instead
        // of losing the write.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, items, JsonOptions);
                }
                // Atomic on the same volume (MoveFileEx with REPLACE_EXISTING),
                // so a crash mid-write can never truncate the history.
                File.Move(tmp, path, overwrite: true);
                return;
            }
            catch (Exception ex)
            {
                log?.Invoke($"history write failed (attempt {attempt + 1}): {ex.Message}");
                Thread.Sleep(60);
            }
        }
    }

    // MARK: - Mutations

    public void Add(ClipboardItem incoming)
    {
        // Deduplicate text / link / file content: drop the old copy, keep its
        // pinned state and custom name, and re-insert at the top.
        if (incoming.Kind != ClipboardItemKind.Image)
        {
            var index = _items.FindIndex(existing => existing.MatchesContent(incoming));
            if (index >= 0)
            {
                var old = _items[index];
                incoming.Pinned = old.Pinned;
                incoming.CustomName ??= old.CustomName;
                _items.RemoveAt(index);
            }
        }

        _items.Insert(0, incoming);
        Resort();
        Prune(save: false);
        Save();
        Mutated();
    }

    /// <summary>Using an item (copy/paste from history) moves it back to the top,
    /// so recently-used content stays first — like a real clipboard manager.</summary>
    public void Bump(ClipboardItem item)
    {
        var found = Find(item);
        if (found is null) return;
        found.CreatedAt = DateTimeOffset.Now;
        Resort();
        Save();
        Mutated();
    }

    public void Delete(ClipboardItem item)
    {
        var found = Find(item);
        if (found is null) return;
        DeleteImageFile(found);
        _items.Remove(found);
        Save();
        Mutated();
    }

    public void TogglePin(ClipboardItem item)
    {
        var found = Find(item);
        if (found is null) return;
        found.Pinned = !found.Pinned;
        Resort();
        Save();
        Mutated();
    }

    public void Rename(ClipboardItem item, string name)
    {
        var found = Find(item);
        if (found is null) return;
        var trimmed = name.Trim();
        found.CustomName = trimmed.Length == 0 ? null : trimmed;
        Save();
        Mutated();
    }

    public void UpdateText(ClipboardItem item, string text)
    {
        var found = Find(item);
        if (found is null) return;
        found.Text = text;
        // Re-derive link vs text so an edited URL gets the right kind/header.
        if (found.Kind is ClipboardItemKind.Text or ClipboardItemKind.Link)
        {
            found.Kind = ClipboardItem.ClassifyText(text);
        }
        found.RefreshTextDerivatives();

        // Merge any pre-existing item that now shares this content.
        var duplicate = _items.FirstOrDefault(other => other.Id != found.Id && other.MatchesContent(found));
        if (duplicate is not null)
        {
            if (duplicate.Pinned) found.Pinned = true;
            _items.Remove(duplicate);
            DeleteImageFile(duplicate);
        }

        Resort();
        Save();
        Mutated();
    }

    public void ClearAll()
    {
        foreach (var item in _items.Where(i => !i.Pinned)) DeleteImageFile(item);
        _items.RemoveAll(i => !i.Pinned);
        Save();
        Mutated();
    }

    // MARK: - Images

    /// <summary>
    /// PNG-encoding a large screenshot takes hundreds of milliseconds, so it
    /// runs on the IO queue — and the item is only added once the file is on
    /// disk. Publishing the name before the write landed let a paste of the
    /// fresh item read a missing file (wiping the clipboard) and left its card
    /// rendering a placeholder.
    /// </summary>
    public void AddImage(byte[] data, string? sourceAppId, string? sourceAppName)
    {
        var name = Guid.NewGuid().ToString("D") + ".png";
        var path = Path.Combine(ImagesDirectory, name);
        _ = _io.Enqueue(() =>
        {
            try
            {
                Directory.CreateDirectory(ImagesDirectory);
                if (!_imageEncoder.WritePng(data, path))
                {
                    File.WriteAllBytes(path, data);
                }
            }
            catch (Exception ex)
            {
                _log?.Invoke($"could not save the clipboard image: {ex.Message}");
                return;
            }
            _postToOwner(() => Add(ClipboardItem.Create(
                ClipboardItemKind.Image,
                imageFileName: name,
                sourceAppId: sourceAppId,
                sourceAppName: sourceAppName)));
        });
    }

    public string? ImagePath(ClipboardItem item) =>
        item.ImageFileName is null ? null : Path.Combine(ImagesDirectory, item.ImageFileName);

    private void DeleteImageFile(ClipboardItem item)
    {
        if (item.ImageFileName is null) return;
        ImageFileRemoved?.Invoke(item.ImageFileName);
        var path = Path.Combine(ImagesDirectory, item.ImageFileName);
        _ = _io.Enqueue(() => TryDelete(path));
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            _log?.Invoke($"could not delete {path}: {ex.Message}");
        }
    }

    // MARK: - Housekeeping

    private ClipboardItem? Find(ClipboardItem item) => _items.FirstOrDefault(i => i.Id == item.Id);

    /// <summary>Pinned first, then newest first.</summary>
    private void Resort()
    {
        // OrderBy is a stable sort; List.Sort is not, and an unstable order
        // makes cards swap places for no reason when timestamps tie.
        var sorted = _items
            .OrderByDescending(i => i.Pinned)
            .ThenByDescending(i => i.CreatedAt)
            .ToList();
        _items.Clear();
        _items.AddRange(sorted);
    }

    public void Prune() => Prune(save: true);

    private void Prune(bool save)
    {
        var changed = false;

        var maxAge = _settings.Retention.MaxAge();
        if (maxAge is not null)
        {
            var cutoff = DateTimeOffset.Now - maxAge.Value;
            var expired = _items.Where(i => !i.Pinned && i.CreatedAt < cutoff).ToList();
            if (expired.Count > 0)
            {
                foreach (var item in expired)
                {
                    DeleteImageFile(item);
                    _items.Remove(item);
                }
                changed = true;
            }
        }

        var cap = Math.Max(1, _settings.MaxItems);
        var unpinned = _items.Where(i => !i.Pinned).ToList();
        if (unpinned.Count > cap)
        {
            // The list is already sorted newest-first, so the tail is oldest.
            foreach (var item in unpinned.Skip(cap))
            {
                DeleteImageFile(item);
                _items.Remove(item);
            }
            changed = true;
        }

        if (!changed) return;
        if (save)
        {
            Save();
            Mutated();
        }
    }

    private void Mutated()
    {
        Version++;
        Changed?.Invoke();
    }
}
