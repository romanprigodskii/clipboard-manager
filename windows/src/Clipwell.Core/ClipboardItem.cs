using System.Text.Json.Serialization;

namespace Clipwell.Core;

public enum ClipboardItemKind
{
    Text,
    Link,
    Image,
    File,
    Color,
}

/// <summary>A single entry in the clipboard history.</summary>
public sealed class ClipboardItem
{
    [JsonPropertyName("id")] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonPropertyName("kind")] public ClipboardItemKind Kind { get; set; }
    [JsonPropertyName("createdAt")] public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    [JsonPropertyName("pinned")] public bool Pinned { get; set; }

    /// <summary>Plain string payload for Text / Link / Color.</summary>
    [JsonPropertyName("text")] public string? Text { get; set; }

    /// <summary>File system paths for File.</summary>
    [JsonPropertyName("filePaths")] public string[]? FilePaths { get; set; }

    /// <summary>File name (inside the images directory) for Image.</summary>
    [JsonPropertyName("imageFileName")] public string? ImageFileName { get; set; }

    /// <summary>Identifies the source app; on Windows this is its executable path
    /// (the icon cache key), mirroring the bundle id used on macOS.</summary>
    [JsonPropertyName("sourceBundleID")] public string? SourceAppId { get; set; }
    [JsonPropertyName("sourceAppName")] public string? SourceAppName { get; set; }

    /// <summary>User-provided name (via "Rename"). Overrides the default title.</summary>
    [JsonPropertyName("customName")] public string? CustomName { get; set; }

    /// <summary>Bounded excerpt of <see cref="Text"/> for card rendering. A copy
    /// from a browser or an IDE can be megabytes; laying that out per frame
    /// freezes the bar.</summary>
    [JsonPropertyName("textPreview")] public string? TextPreview { get; set; }

    /// <summary>Cached length of <see cref="Text"/> — measuring a huge string on
    /// every footer render is O(n).</summary>
    [JsonPropertyName("charCount")] public int? CharCount { get; set; }

    public ClipboardItem() { }

    public static ClipboardItem Create(
        ClipboardItemKind kind,
        string? text = null,
        string[]? filePaths = null,
        string? imageFileName = null,
        string? sourceAppId = null,
        string? sourceAppName = null,
        string? customName = null,
        DateTimeOffset? createdAt = null,
        bool pinned = false)
    {
        var item = new ClipboardItem
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            CreatedAt = createdAt ?? DateTimeOffset.Now,
            Pinned = pinned,
            Text = text,
            FilePaths = filePaths,
            ImageFileName = imageFileName,
            SourceAppId = sourceAppId,
            SourceAppName = sourceAppName,
            CustomName = customName,
        };
        item.RefreshTextDerivatives();
        return item;
    }

    /// <summary>Shallow copy. Used to snapshot the history for the off-thread
    /// save: the items are reference types, so without a copy a mutation on the
    /// UI thread could be half-written into the file being encoded.</summary>
    public ClipboardItem Clone() => (ClipboardItem)MemberwiseClone();

    [JsonIgnore] public int CharacterCount => CharCount ?? Text?.Length ?? 0;

    /// <summary>Excerpt to show on a card, never the full payload.</summary>
    [JsonIgnore] public string Preview => TextPreview ?? Text ?? string.Empty;

    /// <summary>Content equality for dedup. Compares cached counts before
    /// payloads so scanning the whole history doesn't touch every byte.</summary>
    public bool MatchesContent(ClipboardItem other)
    {
        if (Kind != other.Kind) return false;
        switch (Kind)
        {
            case ClipboardItemKind.Text:
            case ClipboardItemKind.Link:
            case ClipboardItemKind.Color:
                return CharacterCount == other.CharacterCount
                    && string.Equals(Text, other.Text, StringComparison.Ordinal);
            case ClipboardItemKind.File:
                return SamePaths(FilePaths, other.FilePaths);
            default:
                // Images are never deduplicated (comparing pixels is not worth it).
                return false;
        }
    }

    private static bool SamePaths(string[]? a, string[]? b)
    {
        if (a is null || b is null) return a is null && b is null;
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            // Windows paths are case-insensitive, so "C:\A.txt" and "c:\a.txt"
            // are the same clipboard content and must dedup.
            if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    /// <summary>Recompute the cached preview/count. Call after Text changes; also
    /// used to fill in items persisted before these fields existed.</summary>
    public void RefreshTextDerivatives()
    {
        CharCount = Text?.Length ?? 0;
        TextPreview = Text is null ? null : MakePreview(Text);
    }

    /// <summary>Excerpt shown on a card: at most 700 characters and 9 lines.</summary>
    internal static string MakePreview(string text)
    {
        var excerpt = text.Length > 700 ? text.Substring(0, 700) : text;
        // Normalise CRLF/CR so the card doesn't render stray control glyphs.
        excerpt = excerpt.Replace("\r\n", "\n").Replace('\r', '\n');

        var cut = -1;
        var lines = 0;
        for (var i = 0; i < excerpt.Length; i++)
        {
            if (excerpt[i] != '\n') continue;
            if (++lines != 9) continue;
            cut = i;
            break;
        }
        return cut < 0 ? excerpt : excerpt.Substring(0, cut);
    }

    /// <summary>Classify a plain string as Link (a bare http/https URL) or Text.</summary>
    public static ClipboardItemKind ClassifyText(string s)
    {
        var trimmed = s.Trim();
        if (trimmed.Length == 0) return ClipboardItemKind.Text;
        foreach (var ch in trimmed)
        {
            if (char.IsWhiteSpace(ch)) return ClipboardItemKind.Text;
        }
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return ClipboardItemKind.Link;
        }
        return ClipboardItemKind.Text;
    }

    /// <summary>Host of a Link item, for the card footer.</summary>
    public string? LinkHost()
    {
        if (Text is null) return null;
        return Uri.TryCreate(Text.Trim(), UriKind.Absolute, out var uri) ? uri.Host : null;
    }
}
