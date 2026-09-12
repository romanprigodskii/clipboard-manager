using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clipwell.Interop;

namespace Clipwell.Clipboard;

/// <summary>
/// Turns clipboard image bytes into a WPF bitmap.
///
/// CF_DIB / CF_DIBV5 are a raw BITMAPINFOHEADER (or V4/V5) plus pixels, with no
/// file header — so we prepend one and let the platform BMP decoder do the
/// work. That is far more reliable than hand-rolled pixel copying, and it is
/// the WIC decoder rather than GDI+, which is why 32-bit screenshots do not
/// come out black here.
/// </summary>
internal static class DibDecoder
{
    private const int BitmapFileHeaderSize = 14;
    private const uint BI_RGB = 0;
    private const uint BI_BITFIELDS = 3;

    /// <summary>Pixel count above which the "is the alpha channel empty?"
    /// safety check is skipped — it would mean copying tens of megabytes.</summary>
    private const long AlphaCheckPixelLimit = 30_000_000;

    public static bool LooksLikePng(byte[] bytes) =>
        bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;

    public static BitmapSource? Decode(byte[] bytes)
    {
        try
        {
            return LooksLikePng(bytes) ? DecodeStream(bytes) : DecodeDib(bytes);
        }
        catch (Exception ex)
        {
            Log.Error("decoding the clipboard image failed", ex);
            return null;
        }
    }

    private static BitmapSource? DecodeStream(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    private static BitmapSource? DecodeDib(byte[] dib)
    {
        if (dib.Length < 40) return null;

        var headerSize = BitConverter.ToUInt32(dib, 0);
        if (headerSize < 40 || headerSize > dib.Length) return null;

        var bitCount = BitConverter.ToUInt16(dib, 14);
        var compression = BitConverter.ToUInt32(dib, 16);
        var colorsUsed = BitConverter.ToUInt32(dib, 32);

        // Where the pixels start = file header + info header + colour table.
        var paletteBytes = 0L;
        if (bitCount <= 8)
        {
            var entries = colorsUsed != 0 ? colorsUsed : 1u << bitCount;
            paletteBytes = entries * 4L;
        }
        else if (compression == BI_BITFIELDS && headerSize == 40)
        {
            // The three channel masks follow a plain BITMAPINFOHEADER.
            paletteBytes = 12;
        }

        var offset = BitmapFileHeaderSize + headerSize + paletteBytes;
        if (offset >= BitmapFileHeaderSize + dib.Length) return null;

        var file = new byte[BitmapFileHeaderSize + dib.Length];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BitConverter.GetBytes(file.Length).CopyTo(file, 2);      // bfSize
        BitConverter.GetBytes((int)offset).CopyTo(file, 10);     // bfOffBits
        dib.CopyTo(file, BitmapFileHeaderSize);

        using var stream = new MemoryStream(file, writable: false);
        var decoder = new BmpBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0) return null;
        var frame = decoder.Frames[0];

        // A 32-bit BI_RGB DIB has an undefined fourth byte. Some producers
        // leave it at zero, which decodes to a fully transparent image — the
        // classic "my screenshot pasted as nothing" bug. Make it opaque.
        var result = bitCount == 32 && compression == BI_RGB ? MakeOpaqueIfBlank(frame) : frame;
        result.Freeze();
        return result;
    }

    private static BitmapSource MakeOpaqueIfBlank(BitmapSource source)
    {
        if (source.Format != PixelFormats.Bgra32 && source.Format != PixelFormats.Pbgra32) return source;
        if ((long)source.PixelWidth * source.PixelHeight > AlphaCheckPixelLimit) return source;

        var stride = source.PixelWidth * 4;
        var pixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(pixels, stride, 0);

        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0) return source;   // real alpha data — keep it
        }

        for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 0xFF;

        var opaque = BitmapSource.Create(source.PixelWidth, source.PixelHeight,
                                         source.DpiX <= 0 ? 96 : source.DpiX,
                                         source.DpiY <= 0 ? 96 : source.DpiY,
                                         PixelFormats.Bgra32, null, pixels, stride);
        opaque.Freeze();
        return opaque;
    }
}
