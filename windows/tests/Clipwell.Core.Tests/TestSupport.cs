using Clipwell.Core;

namespace Clipwell.Core.Tests;

internal sealed class FakeSettings : IStoreSettings
{
    private Retention _retention = Retention.SevenDays;
    private int _maxItems = 200;

    public Retention Retention
    {
        get => _retention;
        set { _retention = value; Changed?.Invoke(this, EventArgs.Empty); }
    }

    public int MaxItems
    {
        get => _maxItems;
        set { _maxItems = value; Changed?.Invoke(this, EventArgs.Empty); }
    }

    public event EventHandler? Changed;
}

/// <summary>Writes the bytes verbatim — the real encoder re-encodes to PNG with
/// WPF codecs, which are not available off Windows.</summary>
internal sealed class PassthroughEncoder : IImageEncoder
{
    public bool Succeed { get; set; } = true;

    public bool WritePng(byte[] source, string destinationPath)
    {
        if (!Succeed) return false;
        File.WriteAllBytes(destinationPath, source);
        return true;
    }
}

/// <summary>A disposable temp folder plus a store wired for synchronous tests.</summary>
internal sealed class StoreFixture : IDisposable
{
    public StoreFixture(FakeSettings? settings = null, IImageEncoder? encoder = null)
    {
        Directory.CreateDirectory(Root);
        Settings = settings ?? new FakeSettings();
        Encoder = encoder ?? new PassthroughEncoder();
        Store = Create();
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "clipwell-tests", Guid.NewGuid().ToString("N"));
    public FakeSettings Settings { get; }
    public IImageEncoder Encoder { get; }
    public ClipboardStore Store { get; private set; }
    public List<Action> Posted { get; } = new();

    /// <summary>Re-open the store from disk, as a relaunch would.</summary>
    public ClipboardStore Reopen()
    {
        Store.Flush();
        Store = Create();
        return Store;
    }

    /// <summary>Re-open without writing first — for tests that hand-craft
    /// items.json and must not have it overwritten by the live store.</summary>
    public ClipboardStore ReopenFromDisk()
    {
        Store = Create();
        return Store;
    }

    /// <summary>Wait for the background IO queue (image writes run there, and
    /// an image item only appears once its file is on disk).</summary>
    public void Drain() => Store.Flush();

    private ClipboardStore Create()
    {
        // postToOwner runs inline: the owner thread in a test *is* the test.
        var store = new ClipboardStore(Root, Settings, Encoder, action => action(), _ => { })
        {
            SaveDebounceMs = 0,
        };
        return store;
    }

    public void Dispose()
    {
        try
        {
            Store.Flush();
            Directory.Delete(Root, recursive: true);
        }
        catch
        {
            // Best effort; a leftover temp folder must not fail a test run.
        }
    }
}

internal static class Make
{
    public static ClipboardItem Text(string text, DateTimeOffset? at = null, bool pinned = false) =>
        ClipboardItem.Create(ClipboardItemKind.Text, text: text, createdAt: at, pinned: pinned);

    public static ClipboardItem File(params string[] paths) =>
        ClipboardItem.Create(ClipboardItemKind.File, filePaths: paths);
}
