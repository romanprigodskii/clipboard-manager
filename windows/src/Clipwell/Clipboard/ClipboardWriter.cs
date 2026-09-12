using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media.Imaging;
using Clipwell.Core;
using Clipwell.Interop;

namespace Clipwell.Clipboard;

/// <summary>Puts a history item back on the system clipboard.</summary>
internal static class ClipboardWriter
{
    private const int Attempts = 10;
    private const int RetryMs = 40;

    /// <summary>DROPEFFECT_COPY — without it Explorer may treat a pasted file
    /// list as a move, or refuse the paste entirely.</summary>
    private static readonly byte[] PreferredDropEffectCopy = BitConverter.GetBytes(5);

    public static bool Write(ClipboardItem item, ClipboardStore store, bool asPlainText)
    {
        var data = new DataObject();

        switch (item.Kind)
        {
            case ClipboardItemKind.Text:
            case ClipboardItemKind.Link:
            case ClipboardItemKind.Color:
                data.SetText(item.Text ?? string.Empty, TextDataFormat.UnicodeText);
                break;

            case ClipboardItemKind.File:
                var paths = item.FilePaths ?? Array.Empty<string>();
                if (paths.Length == 0) return false;
                if (asPlainText)
                {
                    data.SetText(string.Join(Environment.NewLine, paths), TextDataFormat.UnicodeText);
                }
                else
                {
                    var list = new StringCollection();
                    list.AddRange(paths);
                    data.SetFileDropList(list);
                    data.SetData("Preferred DropEffect", new MemoryStream(PreferredDropEffectCopy));
                    // Also as text, so a text field gets the path instead of nothing.
                    data.SetText(string.Join(Environment.NewLine, paths), TextDataFormat.UnicodeText);
                }
                break;

            case ClipboardItemKind.Image:
                // Load before touching the clipboard: a missing or corrupt file
                // must not wipe what the user currently has.
                var path = store.ImagePath(item);
                if (path is null || !File.Exists(path)) return false;
                BitmapSource bitmap;
                byte[] png;
                try
                {
                    png = File.ReadAllBytes(path);
                    using var stream = new MemoryStream(png, writable: false);
                    var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                                                   BitmapCacheOption.OnLoad);
                    frame.Freeze();
                    bitmap = frame;
                }
                catch (Exception ex)
                {
                    Log.Error($"could not read the image for pasting ({path})", ex);
                    return false;
                }
                // PNG first for apps that prefer it (browsers, chat clients,
                // anything that cares about transparency); the bitmap covers
                // Paint, Word and the rest.
                data.SetData("PNG", new MemoryStream(png));
                data.SetImage(bitmap);
                break;

            default:
                return false;
        }

        if (!SetWithRetry(data)) return false;

        // Don't let the monitor record our own write as a new entry.
        AppServices.Monitor?.AcknowledgeCurrentChange();
        return true;
    }

    private static bool SetWithRetry(DataObject data)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            try
            {
                // copy: true renders every format now, so the content survives
                // Clipwell exiting.
                System.Windows.Clipboard.SetDataObject(data, copy: true);
                return true;
            }
            catch (Exception ex)
            {
                // Another app is holding the clipboard open. This is routine on
                // Windows, not an error worth telling the user about.
                if (attempt == Attempts - 1)
                {
                    Log.Error("could not write to the clipboard", ex);
                    return false;
                }
                Thread.Sleep(RetryMs);
            }
        }
        return false;
    }
}

/// <summary>The one piece of global wiring: the writer has to be able to tell
/// the monitor to ignore the change it just caused.</summary>
internal static class AppServices
{
    public static ClipboardMonitor? Monitor { get; set; }
}
