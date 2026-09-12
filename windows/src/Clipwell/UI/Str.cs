using Clipwell.Core;

namespace Clipwell.UI;

/// <summary>
/// Localised strings as static fields so XAML can use {x:Static} — no binding
/// plumbing, no converters, and a typo is a compile error rather than an empty
/// label at runtime.
/// </summary>
public static class Str
{
    public static readonly string AppName = "Clipwell";
    public static readonly string HotkeyDisplay = "Ctrl+Shift+V";

    // Bar
    public static readonly string BarPlaceholder = L.Get("bar.placeholder");
    public static readonly string BarDeleteHint = L.Get("bar.delete_hint");
    public static readonly string BarNewItemHelp = L.Get("bar.new_item.help");
    public static readonly string BarSettingsHelp = L.Get("bar.settings.help");
    public static readonly string BarClearHelp = L.Get("bar.clear.help");
    public static readonly string BarEmpty = L.Get("bar.empty");
    public static readonly string BarNoResults = L.Get("bar.no_results");

    // Context menu
    public static readonly string CtxPastePlain = L.Get("ctx.paste_plain");
    public static readonly string CtxCopy = L.Get("ctx.copy");
    public static readonly string CtxEdit = L.Get("ctx.edit");
    public static readonly string CtxRename = L.Get("ctx.rename");
    public static readonly string CtxPreview = L.Get("ctx.preview");
    public static readonly string CtxDelete = L.Get("ctx.delete");

    // Settings
    public static readonly string SettingsTitle = L.Get("window.settings");
    public static readonly string SettingsSubtitle = L.Get("s.subtitle");
    public static readonly string SectionHistory = L.Get("s.section.history").ToUpperInvariant();
    public static readonly string SectionGeneral = L.Get("s.section.general").ToUpperInvariant();
    public static readonly string Keep = L.Get("s.keep");
    public static readonly string MaxItems = L.Get("s.max_items");
    public static readonly string Launch = L.Get("s.launch");
    public static readonly string Hotkey = L.Get("s.hotkey");
    public static readonly string AutoPaste = L.Get("s.auto_paste");
    public static readonly string AutoPasteHint = L.Get("s.auto_paste.hint");
    public static readonly string ClearHistory = L.Get("s.clear");
    public static readonly string Storage = L.Get("s.storage");
    public static readonly string OpenFolder = L.Get("s.open_folder");

    // Buttons
    public static readonly string Ok = L.Get("btn.ok");
    public static readonly string Cancel = L.Get("btn.cancel");
    public static readonly string Close = L.Get("btn.close");
    public static readonly string Clear = L.Get("btn.clear");
}
