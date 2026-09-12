using System.Windows.Media.Imaging;
using Clipwell.Core;
using Clipwell.Interop;

namespace Clipwell.Clipboard;

/// <summary>
/// Writes captured clipboard images to disk as PNG. Runs on the store's
/// background IO queue — encoding a 4K screenshot takes long enough to be felt
/// on the UI thread.
/// </summary>
internal sealed class WpfImageEncoder : IImageEncoder
{
    public bool WritePng(byte[] source, string destinationPath)
    {
        try
        {
            // Already a PNG (the format browsers publish): store it verbatim,
            // no re-encode, no quality or transparency loss.
            if (DibDecoder.LooksLikePng(source))
            {
                File.WriteAllBytes(destinationPath, source);
                return true;
            }

            var bitmap = DibDecoder.Decode(source);
            if (bitmap is null) return false;

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(destinationPath);
            encoder.Save(stream);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("encoding the clipboard image failed", ex);
            return false;
        }
    }
}
