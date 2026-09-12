using System.Windows;
using System.Windows.Media;
using Clipwell.Core;
using Clipwell.Interop;

namespace Clipwell.UI;

/// <summary>Large preview (Space, or "Preview" in the context menu).</summary>
public partial class PreviewWindow : Window
{
    /// <summary>Text layout cost grows with length, and a copy from a browser
    /// can be megabytes — beyond this the preview shows an excerpt.</summary>
    private const int TextLimit = 30_000;

    private PreviewWindow()
    {
        InitializeComponent();
    }

    /// <summary>One row of the file list.</summary>
    public sealed class FileRow
    {
        public string Path { get; init; } = string.Empty;
        public ImageSource? Icon { get; init; }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Backdrop.MakeToolWindow(handle);
        Backdrop.SetCorners(handle, Native.DWMWCP_ROUND);
    }

    internal static PreviewWindow For(ClipboardItem item, ClipboardStore store, Window? owner)
    {
        var window = new PreviewWindow();
        if (owner is not null) window.Owner = owner;

        window.Header.Background = KindBrushes.For(item.Kind);
        window.TitleText.Text = item.CustomName ?? item.Kind.Label();
        window.TimeText.Text = RelativeTime.String(item.CreatedAt);

        switch (item.Kind)
        {
            case ClipboardItemKind.File:
                var rows = (item.FilePaths ?? Array.Empty<string>())
                    .Select(path => new FileRow { Path = path, Icon = IconCache.ForFile(path) })
                    .ToList();
                window.FileList.ItemsSource = rows;
                window.FileList.Visibility = Visibility.Visible;
                break;

            case ClipboardItemKind.Image:
                var imagePath = store.ImagePath(item);
                if (imagePath is not null) window.ImageContent.Source = ThumbnailCache.Preview(imagePath);
                window.ImageContent.Visibility = Visibility.Visible;
                break;

            default:
                var text = item.Text ?? string.Empty;
                var truncated = text.Length > TextLimit;
                window.BodyText.Text = truncated ? text.Substring(0, TextLimit) : text;
                if (truncated)
                {
                    window.TruncatedNote.Text = L.Format("preview.truncated", TextLimit, item.CharacterCount);
                    window.TruncatedNote.Visibility = Visibility.Visible;
                }
                window.TextContent.Visibility = Visibility.Visible;
                break;
        }

        return window;
    }

    /// <summary>
    /// Centres the preview on the monitor showing the bar — not the one under
    /// the mouse: the bar is keyboard-driven, so the pointer may have drifted
    /// to another display since it opened.
    /// </summary>
    internal void PresentNear(IntPtr barHandle)
    {
        // ShowActivated is false, so the bar keeps the keyboard focus and Esc /
        // Space still reach its key handler — the same reason the Mac build
        // uses a non-activating panel here.
        Show();
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var monitor = barHandle != IntPtr.Zero
            ? Native.MonitorFromWindow(barHandle, Native.MONITOR_DEFAULTTONEAREST)
            : BarPlacement.ActiveMonitor(IntPtr.Zero);
        var work = BarPlacement.WorkArea(monitor);
        var scale = BarPlacement.ScaleFor(monitor);
        var widthPx = (int)Math.Round(Width * scale);
        var heightPx = (int)Math.Round(Height * scale);
        if (work.Width > 0 && work.Height > 0)
        {
            var x = work.Left + (work.Width - widthPx) / 2;
            var y = work.Top + (work.Height - heightPx) / 2;
            Native.SetWindowPos(handle, Native.HWND_TOPMOST, x, y, widthPx, heightPx,
                                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        }
    }
}
