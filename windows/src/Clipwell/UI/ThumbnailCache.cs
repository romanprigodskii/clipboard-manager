using System.Windows.Media.Imaging;
using Clipwell.Interop;

namespace Clipwell.UI;

/// <summary>
/// Downsampled clipboard-image thumbnails from a bounded cache.
///
/// WPF re-realises card visuals while scrolling and after every search
/// keystroke; decoding a full-size screenshot each time is visible jank.
/// DecodePixelWidth makes the codec decode straight to the size we draw, which
/// costs a fraction of the CPU and memory of a full decode plus scale.
/// </summary>
internal static class ThumbnailCache
{
    private const int Capacity = 40;
    private const int CardPixelWidth = 512;
    private const int PreviewPixelWidth = 1600;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<string> Order = new();

    public static BitmapSource? Card(string name, string path)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(name, out var cached))
            {
                Touch(name);
                return cached;
            }
        }

        var image = Decode(path, CardPixelWidth);
        if (image is null) return null;

        lock (Gate)
        {
            Cache[name] = image;
            Order.AddFirst(name);
            while (Order.Count > Capacity)
            {
                var oldest = Order.Last;
                if (oldest is null) break;
                Order.RemoveLast();
                Cache.Remove(oldest.Value);
            }
        }
        return image;
    }

    /// <summary>Bigger one-off decode for the preview window — not cached, so
    /// two sizes never fight over one key.</summary>
    public static BitmapSource? Preview(string path) => Decode(path, PreviewPixelWidth);

    public static void Remove(string? name)
    {
        if (name is null) return;
        lock (Gate)
        {
            Cache.Remove(name);
            var node = Order.Find(name);
            if (node is not null) Order.Remove(node);
        }
    }

    private static void Touch(string name)
    {
        var node = Order.Find(name);
        if (node is null) return;
        Order.Remove(node);
        Order.AddFirst(node);
    }

    private static BitmapSource? Decode(string path, int pixelWidth)
    {
        try
        {
            if (!File.Exists(path)) return null;

            using var stream = File.OpenRead(path);

            // Read the real size first: DecodePixelWidth larger than the image
            // would *upscale* it — more memory for a blurrier card.
            var probe = BitmapDecoder.Create(stream,
                BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation,
                BitmapCacheOption.None);
            if (probe.Frames.Count == 0) return null;
            var natural = probe.Frames[0].PixelWidth;

            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = stream;
            if (natural > pixelWidth) image.DecodePixelWidth = pixelWidth;
            // OnLoad decodes now, so the file is not kept open — otherwise
            // deleting the item would fail while its card is on screen.
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Log.Error($"could not decode the thumbnail {path}", ex);
            return null;
        }
    }
}
