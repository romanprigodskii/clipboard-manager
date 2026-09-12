using Clipwell.Core;

namespace Clipwell.UI;

/// <summary>
/// What the bar can ask the app to do — the same seam as the Mac build's
/// PasteActions protocol, so the window never talks to the clipboard, the
/// store's persistence or the hot key directly.
/// </summary>
internal interface IBarActions
{
    /// <summary>Name of the app the bar opened over ("Paste into ‹app›").</summary>
    string PreviousAppName { get; }

    /// <summary>Used to pick the monitor when the cursor position is unavailable.</summary>
    IntPtr PreviousWindowHandle { get; }

    bool IsPreviewOpen { get; }

    void Paste(ClipboardItem item, bool asPlainText);
    void Copy(ClipboardItem item);
    void Delete(ClipboardItem item);
    void TogglePin(ClipboardItem item);
    void Rename(ClipboardItem item);
    void Edit(ClipboardItem item);
    void Preview(ClipboardItem item);
    void ClosePreview();
    void CloseBar();
    void NewTextItem();
    void ShowSettings();
    void Quit();
}
