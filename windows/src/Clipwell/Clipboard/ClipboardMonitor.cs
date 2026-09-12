using System.Windows.Threading;
using Clipwell.Core;
using Clipwell.Interop;

namespace Clipwell.Clipboard;

/// <summary>
/// Records new clipboard content into the store.
///
/// Unlike macOS, Windows has a real notification (WM_CLIPBOARDUPDATE), so there
/// is no polling: nothing to wake the CPU up every 400 ms, and no copy missed
/// between two polls.
/// </summary>
internal sealed class ClipboardMonitor : IDisposable
{
    /// <summary>Apps publish their formats in several passes (Office writes
    /// half a dozen), each of which raises an update. Coalesce them.</summary>
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(120);

    private readonly ClipboardStore _store;
    private readonly MessageWindow _window;
    private readonly DispatcherTimer _timer;

    private uint _acknowledged;
    private bool _listening;

    public ClipboardMonitor(MessageWindow window, ClipboardStore store)
    {
        _window = window;
        _store = store;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Debounce };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Capture();
        };
    }

    public void Start()
    {
        if (_listening) return;
        _window.Message += OnMessage;
        _listening = Native.AddClipboardFormatListener(_window.Handle);
        if (!_listening)
        {
            Log.Write("AddClipboardFormatListener failed — clipboard history will not update.");
            return;
        }
        // Whatever is on the clipboard right now was put there before we
        // started; treat it as already seen so launching the app does not
        // duplicate the user's last copy.
        _acknowledged = Native.GetClipboardSequenceNumber();
    }

    /// <summary>Tell the monitor that the current clipboard contents were
    /// produced by us (during a paste), so they are not recaptured.</summary>
    public void AcknowledgeCurrentChange() => _acknowledged = Native.GetClipboardSequenceNumber();

    private bool OnMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != Native.WM_CLIPBOARDUPDATE) return false;
        // Restart the timer: while updates keep arriving we keep waiting.
        _timer.Stop();
        _timer.Start();
        return true;
    }

    private void Capture()
    {
        var sequence = Native.GetClipboardSequenceNumber();
        if (sequence == _acknowledged) return;   // our own write, or nothing new
        _acknowledged = sequence;

        var payload = ClipboardReader.Read(_window.Handle);
        switch (payload.Kind)
        {
            case ClipboardPayloadKind.Excluded:
                Log.Write("clipboard change skipped: the source app marked it as excluded.");
                return;

            case ClipboardPayloadKind.Files:
                _store.Add(ClipboardItem.Create(ClipboardItemKind.File, filePaths: payload.Files,
                                                sourceAppId: SourceId(out var filesApp), sourceAppName: filesApp));
                return;

            case ClipboardPayloadKind.Text:
                var text = payload.Text!;
                _store.Add(ClipboardItem.Create(ClipboardItem.ClassifyText(text), text: text,
                                                sourceAppId: SourceId(out var textApp), sourceAppName: textApp));
                return;

            case ClipboardPayloadKind.Image:
                // The item appears once the PNG is on disk (off the UI thread).
                _store.AddImage(payload.ImageBytes!, SourceId(out var imageApp), imageApp);
                return;
        }
    }

    /// <summary>
    /// Which app produced this content. GetClipboardOwner is the accurate
    /// answer — the foreground window can already have changed by the time the
    /// notification reaches us — with the foreground window as a fallback for
    /// apps that clear their ownership.
    /// </summary>
    private static string? SourceId(out string? appName)
    {
        var owner = Native.GetClipboardOwner();
        if (owner == IntPtr.Zero || WindowFocus.IsOurs(owner)) owner = Native.GetForegroundWindow();
        if (owner == IntPtr.Zero || WindowFocus.IsOurs(owner))
        {
            appName = null;
            return null;
        }
        var target = WindowFocus.Describe(owner);
        appName = target.AppName;
        return target.ProcessPath;
    }

    public void Dispose()
    {
        _timer.Stop();
        if (!_listening) return;
        Native.RemoveClipboardFormatListener(_window.Handle);
        _window.Message -= OnMessage;
        _listening = false;
    }
}
