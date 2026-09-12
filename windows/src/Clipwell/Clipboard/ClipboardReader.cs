using System.Runtime.InteropServices;
using Clipwell.Interop;

namespace Clipwell.Clipboard;

internal enum ClipboardPayloadKind
{
    None,
    /// <summary>Content an app asked every clipboard manager to ignore
    /// (password managers do this) — never stored.</summary>
    Excluded,
    Text,
    Files,
    Image,
}

internal sealed record ClipboardPayload(
    ClipboardPayloadKind Kind,
    string? Text = null,
    string[]? Files = null,
    byte[]? ImageBytes = null)
{
    public static readonly ClipboardPayload None = new(ClipboardPayloadKind.None);
    public static readonly ClipboardPayload Excluded = new(ClipboardPayloadKind.Excluded);
}

/// <summary>
/// Reads the clipboard with raw Win32 instead of OLE.
///
/// Two reasons. First, OLE marshalling (System.Windows.Clipboard.GetDataObject)
/// can block for seconds when the owning app renders its data lazily and is
/// busy — on the UI thread that is a visible freeze while the user copies.
/// Second, OpenClipboard genuinely fails when another app holds the clipboard,
/// so it must be retried; the managed wrapper hides that behind an exception
/// that loses the copy.
/// </summary>
internal static class ClipboardReader
{
    private const int OpenAttempts = 10;
    private const int OpenRetryMs = 40;

    /// <summary>
    /// How an app says "don't record this". The first is Microsoft's documented
    /// opt-out for clipboard monitors (1Password, Bitwarden, KeePass and the
    /// rest set it on passwords); the other two are the older convention that
    /// KeePass and several Windows clipboard managers still use.
    /// </summary>
    private static readonly string[] ExcludeMarkers =
    {
        "ExcludeClipboardContentFromMonitorProcessing",
        "ClipboardViewerIgnore",
        "Clipboard Viewer Ignore",
    };

    /// <summary>
    /// Present with a value of 0 means "keep this out of clipboard history",
    /// which is exactly what this app is. Deliberately not including
    /// "CanUploadToCloudClipboard": that one is about syncing to Microsoft's
    /// servers, and honouring it here would silently drop content from apps
    /// that only object to the cloud, not to local history.
    /// </summary>
    private static readonly string[] ZeroMeansExclude =
    {
        "CanIncludeInClipboardHistory",
    };

    public static ClipboardPayload Read(IntPtr owner)
    {
        if (Native.CountClipboardFormats() == 0) return ClipboardPayload.None;

        if (!Open(owner))
        {
            Log.Write("could not open the clipboard for reading; skipping this change.");
            return ClipboardPayload.None;
        }

        try
        {
            var formats = Formats();
            if (IsExcluded(formats)) return ClipboardPayload.Excluded;

            // Same priority as the Mac build: files, then text, then image.
            if (formats.ContainsKey(Native.CF_HDROP))
            {
                var files = ReadFiles();
                if (files is { Length: > 0 }) return new ClipboardPayload(ClipboardPayloadKind.Files, Files: files);
            }

            if (formats.ContainsKey(Native.CF_UNICODETEXT))
            {
                var text = ReadText();
                if (!string.IsNullOrWhiteSpace(text)) return new ClipboardPayload(ClipboardPayloadKind.Text, Text: text);
            }

            // "PNG" first: it is what browsers put on the clipboard and it
            // keeps transparency, which a DIB may not.
            foreach (var (id, name) in formats)
            {
                if (!string.Equals(name, "PNG", StringComparison.OrdinalIgnoreCase)) continue;
                var png = ReadBytes(id);
                if (png is { Length: > 8 }) return new ClipboardPayload(ClipboardPayloadKind.Image, ImageBytes: png);
            }

            foreach (var format in new[] { Native.CF_DIBV5, Native.CF_DIB })
            {
                if (!formats.ContainsKey(format)) continue;
                var dib = ReadBytes(format);
                if (dib is { Length: > 40 }) return new ClipboardPayload(ClipboardPayloadKind.Image, ImageBytes: dib);
            }

            return ClipboardPayload.None;
        }
        catch (Exception ex)
        {
            Log.Error("reading the clipboard failed", ex);
            return ClipboardPayload.None;
        }
        finally
        {
            Native.CloseClipboard();
        }
    }

    private static bool Open(IntPtr owner)
    {
        for (var attempt = 0; attempt < OpenAttempts; attempt++)
        {
            if (Native.OpenClipboard(owner)) return true;
            Thread.Sleep(OpenRetryMs);
        }
        return false;
    }

    private static Dictionary<uint, string> Formats()
    {
        var result = new Dictionary<uint, string>();
        var buffer = new char[256];
        uint format = 0;
        while ((format = Native.EnumClipboardFormats(format)) != 0)
        {
            var name = string.Empty;
            if (format >= 0xC000)   // registered (named) formats live above this
            {
                var length = Native.GetClipboardFormatName(format, buffer, buffer.Length);
                if (length > 0) name = new string(buffer, 0, length);
            }
            result[format] = name;
        }
        return result;
    }

    private static bool IsExcluded(Dictionary<uint, string> formats)
    {
        foreach (var (id, name) in formats)
        {
            if (name.Length == 0) continue;

            foreach (var marker in ExcludeMarkers)
            {
                if (string.Equals(name, marker, StringComparison.OrdinalIgnoreCase)) return true;
            }

            foreach (var marker in ZeroMeansExclude)
            {
                if (!string.Equals(name, marker, StringComparison.OrdinalIgnoreCase)) continue;
                // A DWORD of 0 is the opt-out; anything else is permission.
                var bytes = ReadBytes(id);
                if (bytes is { Length: >= 4 } && BitConverter.ToInt32(bytes, 0) == 0) return true;
            }
        }
        return false;
    }

    private static string? ReadText()
    {
        var handle = Native.GetClipboardData(Native.CF_UNICODETEXT);
        if (handle == IntPtr.Zero) return null;

        var pointer = Native.GlobalLock(handle);
        if (pointer == IntPtr.Zero) return null;
        try
        {
            // Bound the read by the actual block size: a buggy producer may
            // leave the string unterminated, and PtrToStringUni would then walk
            // off the end of the heap block.
            var bytes = (long)Native.GlobalSize(handle);
            var maxChars = (int)Math.Max(0, Math.Min(bytes / 2, int.MaxValue));
            if (maxChars == 0) return null;
            var text = Marshal.PtrToStringUni(pointer, maxChars) ?? string.Empty;
            var terminator = text.IndexOf('\0');
            return terminator >= 0 ? text.Substring(0, terminator) : text;
        }
        finally
        {
            Native.GlobalUnlock(handle);
        }
    }

    private static string[]? ReadFiles()
    {
        var handle = Native.GetClipboardData(Native.CF_HDROP);
        if (handle == IntPtr.Zero) return null;

        // Lock only to keep the block valid while we read it: DragQueryFile
        // wants the HDROP handle itself, which it locks internally.
        var pointer = Native.GlobalLock(handle);
        if (pointer == IntPtr.Zero) return null;
        try
        {
            var count = Native.DragQueryFile(handle, 0xFFFFFFFF, null, 0);
            if (count == 0) return null;

            var files = new List<string>((int)count);
            for (uint i = 0; i < count; i++)
            {
                var length = Native.DragQueryFile(handle, i, null, 0);
                if (length == 0) continue;
                var buffer = new char[length + 1];
                var copied = Native.DragQueryFile(handle, i, buffer, (uint)buffer.Length);
                if (copied > 0) files.Add(new string(buffer, 0, (int)copied));
            }
            return files.Count > 0 ? files.ToArray() : null;
        }
        finally
        {
            Native.GlobalUnlock(handle);
        }
    }

    private static byte[]? ReadBytes(uint format)
    {
        var handle = Native.GetClipboardData(format);
        if (handle == IntPtr.Zero) return null;

        var pointer = Native.GlobalLock(handle);
        if (pointer == IntPtr.Zero) return null;
        try
        {
            var size = (long)Native.GlobalSize(handle);
            if (size <= 0 || size > int.MaxValue) return null;
            var bytes = new byte[size];
            Marshal.Copy(pointer, bytes, 0, (int)size);
            return bytes;
        }
        finally
        {
            Native.GlobalUnlock(handle);
        }
    }
}
