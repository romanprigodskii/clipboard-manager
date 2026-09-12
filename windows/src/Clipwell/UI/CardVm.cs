using System.ComponentModel;
using System.Windows.Media;
using Clipwell.Core;

namespace Clipwell.UI;

/// <summary>
/// One card. Everything the template draws is precomputed here — no converters,
/// no formatting in XAML, and no work repeated when WPF re-realises a card
/// during scrolling.
/// </summary>
public sealed class CardVm : INotifyPropertyChanged
{
    private readonly ClipboardStore _store;
    private ImageSource? _thumbnail;
    private bool _thumbnailResolved;

    internal CardVm(ClipboardItem item, int index, ClipboardStore store, string pasteIntoLabel)
    {
        Item = item;
        Index = index;
        _store = store;
        PasteIntoLabel = pasteIntoLabel;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ClipboardItem Item { get; private set; }
    public Guid Id => Item.Id;

    public int Index { get; private set; }
    public string IndexText => Index.ToString();

    public string PasteIntoLabel { get; private set; }

    public string Title => Item.CustomName ?? Item.Kind.Label();
    public string TimeText => RelativeTime.String(Item.CreatedAt);
    public Brush HeaderBrush => KindBrushes.For(Item.Kind);
    public ImageSource? SourceIcon => IconCache.ForApp(Item.SourceAppId);
    public bool HasSourceIcon => SourceIcon is not null;

    public bool IsTextLike => Item.Kind is ClipboardItemKind.Text or ClipboardItemKind.Link or ClipboardItemKind.Color;
    public bool IsFile => Item.Kind == ClipboardItemKind.File;
    public bool IsImage => Item.Kind == ClipboardItemKind.Image;
    public bool CanEdit => Item.Kind is ClipboardItemKind.Text or ClipboardItemKind.Link;

    public string PreviewText => Item.Preview;

    public string? FirstPath => Item.FilePaths is { Length: > 0 } paths ? paths[0] : null;
    public ImageSource? FileIcon => IconCache.ForFile(FirstPath);
    public string FileName => FirstPath is null ? string.Empty : Path.GetFileName(FirstPath);

    public ImageSource? Thumbnail
    {
        get
        {
            if (_thumbnailResolved) return _thumbnail;
            _thumbnailResolved = true;
            var name = Item.ImageFileName;
            var path = _store.ImagePath(Item);
            if (name is not null && path is not null) _thumbnail = ThumbnailCache.Card(name, path);
            return _thumbnail;
        }
    }

    public bool HasThumbnail => Thumbnail is not null;

    public bool IsPinned => Item.Pinned;

    public string PinLabel => Item.Pinned ? L.Get("ctx.unpin") : L.Get("ctx.pin");

    public string FooterLeft => Item.Kind switch
    {
        ClipboardItemKind.Link => Item.LinkHost() ?? Plural.Characters(Item.CharacterCount),
        ClipboardItemKind.File => FileName.Length > 0 ? FileName : L.Get("kind.file"),
        ClipboardItemKind.Image => L.Get("kind.image"),
        _ => Plural.Characters(Item.CharacterCount),
    };

    /// <summary>Reuse this card for the same item at a possibly new position,
    /// instead of rebuilding the visual (and re-decoding its thumbnail).</summary>
    public void Update(ClipboardItem item, int index, string pasteIntoLabel)
    {
        var imageChanged = item.ImageFileName != Item.ImageFileName;
        Item = item;
        Index = index;
        PasteIntoLabel = pasteIntoLabel;
        if (imageChanged)
        {
            _thumbnail = null;
            _thumbnailResolved = false;
        }
        RaiseAll();
    }

    /// <summary>Re-reads the "2 minutes ago" label while the bar stays open.</summary>
    public void RefreshTime() => Raise(nameof(TimeText));

    private void RaiseAll()
    {
        foreach (var property in new[]
                 {
                     nameof(Item), nameof(Index), nameof(IndexText), nameof(Title), nameof(TimeText),
                     nameof(HeaderBrush), nameof(SourceIcon), nameof(HasSourceIcon), nameof(IsTextLike),
                     nameof(IsFile), nameof(IsImage), nameof(CanEdit), nameof(PreviewText), nameof(FirstPath),
                     nameof(FileIcon), nameof(FileName), nameof(Thumbnail), nameof(HasThumbnail),
                     nameof(IsPinned), nameof(PinLabel), nameof(FooterLeft), nameof(PasteIntoLabel),
                 })
        {
            Raise(property);
        }
    }

    private void Raise(string property) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
