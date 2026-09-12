using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Clipwell.Clipboard;
using Clipwell.Core;
using Clipwell.Interop;
using Clipwell.Settings;
using Clipwell.UI;
using Microsoft.Win32;

namespace Clipwell;

/// <summary>
/// The app itself: owns the history, the hot key, the tray icon and the bar,
/// and is the only place that knows how the pieces fit together. The Mac build
/// calls this AppDelegate.
/// </summary>
internal sealed class AppController : IBarActions, IDisposable
{
    /// <summary>How many times to re-check that the target window has the focus
    /// back before giving up on the automatic paste.</summary>
    private const int MaxPasteAttempts = 15;

    private static readonly TimeSpan FirstPasteDelay = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan PasteRetryDelay = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan PruneInterval = TimeSpan.FromMinutes(5);

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SearchState _ui = new();
    private readonly string _dataFolder;

    private readonly MessageWindow _messages;
    private readonly ClipboardStore _store;
    private readonly ClipboardMonitor _monitor;
    private readonly HotKey _hotKey;
    private readonly TrayIcon _tray;
    private readonly DispatcherTimer _pruneTimer;
    private readonly DispatcherTimer _pasteTimer;

    private BarWindow? _bar;
    private PreviewWindow? _preview;
    private SettingsWindow? _settingsWindow;
    private TargetWindow _previous;
    private int _pasteAttempt;
    private bool _pasteHintShown;
    private DateTime _hiddenAt = DateTime.MinValue;
    private bool _disposed;

    public AppController(string[] args)
    {
        ApplyLanguage(args);
        Theme.Apply();

        _dataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipwell");

        _messages = new MessageWindow("ClipwellMessages");
        _messages.Message += OnMessage;

        _store = new ClipboardStore(_dataFolder, _settings, new WpfImageEncoder(),
                                    action => Application.Current.Dispatcher.BeginInvoke(action),
                                    Log.Write);
        _store.ImageFileRemoved += ThumbnailCache.Remove;
        _store.Changed += OnStoreChanged;

        _monitor = new ClipboardMonitor(_messages, _store);
        AppServices.Monitor = _monitor;

        _hotKey = new HotKey(_messages.Handle);
        _tray = new TrayIcon(_messages, L.Get("tray.tooltip"));
        _tray.LeftClick += OnTrayLeftClick;
        _tray.RightClick += ShowTrayMenu;

        _pruneTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = PruneInterval };
        _pruneTimer.Tick += (_, _) => _store.Prune();

        _pasteTimer = new DispatcherTimer(DispatcherPriority.Send);
        _pasteTimer.Tick += OnPasteTick;
    }

    public bool IsBarVisible { get; private set; }

    // MARK: - Lifecycle

    public void Start(SingleInstance.Command command)
    {
        Log.Write($"Clipwell {VersionString()} started (pid {Environment.ProcessId}, " +
                  $"Windows {Environment.OSVersion.Version}, lang {L.Language}).");

        _monitor.Start();

        if (!_hotKey.Register())
        {
            // A dead shortcut with no explanation is the worst outcome; say so.
            _tray.ShowBalloon(L.Get("alert.hotkey_taken.title"), L.Get("alert.hotkey_taken.body"),
                              warning: true);
        }

        _pruneTimer.Start();

        // Keep the startup entry pointing at wherever the app now lives.
        StartupRegistration.RefreshPathIfEnabled();

        SystemEvents.SessionEnding += OnSessionEnding;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        if (!_settings.DidShowWelcome)
        {
            _settings.DidShowWelcome = true;
            _tray.ShowBalloon(L.Get("tray.welcome.title"), L.Get("tray.welcome.body"));
        }

        // A second launch may have asked for something before handing over.
        HandleCommand(command);
    }

    private static void ApplyLanguage(string[] args)
    {
        // --lang ru / --lang=en, mainly so both languages can be checked
        // without changing the Windows display language.
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            var trimmed = arg.TrimStart('-', '/');
            if (trimmed.StartsWith("lang=", StringComparison.OrdinalIgnoreCase))
            {
                L.Use(trimmed.Substring(5));
                return;
            }
            if (trimmed.Equals("lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                L.Use(args[i + 1]);
                return;
            }
        }

        var stored = AppSettings.Shared.LanguageOverride;
        if (!string.IsNullOrEmpty(stored)) L.Use(stored);
    }

    private static string VersionString()
    {
        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        var plus = version.IndexOf('+');
        return plus > 0 ? version.Substring(0, plus) : version;
    }

    private bool OnMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == Native.WM_HOTKEY && _hotKey.Matches(wParam))
        {
            ToggleBar();
            return true;
        }

        if (msg == (int)SingleInstance.CommandMessage)
        {
            var command = (SingleInstance.Command)wParam.ToInt32();
            Post(() => HandleCommand(command));
            return true;
        }

        if (SystemTheme.IsThemeChange(msg, lParam))
        {
            Theme.Apply();
            return false;
        }

        if (msg == Native.WM_DISPLAYCHANGE)
        {
            // Geometry computed for the old layout is meaningless now.
            HideBar(restoreFocus: false);
            return false;
        }

        return false;
    }

    private void HandleCommand(SingleInstance.Command command)
    {
        switch (command)
        {
            case SingleInstance.Command.Toggle:
                ToggleBar();
                break;
            case SingleInstance.Command.Show:
                ShowBar();
                break;
            case SingleInstance.Command.Settings:
                ShowSettings();
                break;
            case SingleInstance.Command.Quit:
                Quit();
                break;
        }
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        // Logging off or shutting down: a debounced save must not be lost.
        Log.Write($"session ending ({e.Reason}); flushing history.");
        _store.Flush();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => HideBar(restoreFocus: false);

    private void OnStoreChanged()
    {
        if (!IsBarVisible) return;
        // A background capture, a prune or a bump can reorder the list while
        // the bar is open; keep the cards and the selection in step.
        _bar?.Refresh();
    }

    // MARK: - Tray menu

    /// <summary>
    /// Clicking the tray icon puts the taskbar in the foreground, so the bar has
    /// usually closed itself by the time this arrives — toggling then would
    /// reopen it. Treat a click right after such a close as "closed, thanks".
    /// </summary>
    private void OnTrayLeftClick()
    {
        if (!IsBarVisible && DateTime.UtcNow - _hiddenAt < TimeSpan.FromMilliseconds(400)) return;
        ToggleBar();
    }

    private void ShowTrayMenu()
    {
        // The bar would sit behind the menu with no way to dismiss it; on macOS
        // the same click closes it too.
        HideBar(restoreFocus: false);

        using var menu = new PopupMenu();
        // Every action is posted rather than run inline: this code is executing
        // inside the message window's WndProc *and* inside the menu's modal
        // loop, which is the wrong place to tear that window down (Quit) or to
        // start another modal loop (the dialogs).
        menu.Add(L.Get("menu.show"), () => Post(ShowBar));
        menu.AddSeparator();
        menu.Add(L.Get("menu.new_item"), () => Post(NewTextItem));
        menu.Add(L.Get("menu.settings"), () => Post(ShowSettings));
        menu.Add(L.Get("menu.auto_paste"), () => Post(() => _settings.AutoPaste = !_settings.AutoPaste),
                 isChecked: _settings.AutoPaste);
        menu.AddSeparator();
        menu.Add(L.Get("menu.about"), () => Post(ShowAbout));
        menu.AddSeparator();
        menu.Add(L.Get("menu.quit"), Quit);
        menu.ShowAtCursor(_messages.Handle);
    }

    /// <summary>Run an action on the dispatcher, off the current message.</summary>
    private static void Post(Action action) =>
        Application.Current.Dispatcher.BeginInvoke(action, DispatcherPriority.Normal);

    private void ShowAbout()
    {
        HideBar(restoreFocus: false);
        AlertWindow.Show(L.Get("alert.about.title"), L.Get("alert.about.body") +
                         Environment.NewLine + Environment.NewLine + $"Clipwell {VersionString()}",
                         L.Get("btn.close"));
    }

    // MARK: - Bar

    public void ToggleBar()
    {
        if (IsBarVisible)
        {
            HideBar(restoreFocus: true);
        }
        else
        {
            ShowBar();
        }
    }

    public void ShowBar()
    {
        // Idempotent: re-requesting the bar while it is open must not recapture
        // the previous window (which would then be Clipwell itself).
        if (IsBarVisible) return;

        CancelPendingPaste();
        ClosePreview();
        CapturePreviousWindow();

        _store.Prune();
        _ui.Reset();                       // Backspace deletes right away on a fresh open
        _ui.SelectFirst(_ui.Filtered(_store));

        if (_bar is null)
        {
            _bar = new BarWindow(_store, _ui, this);
            _bar.Dismissed += () => HideBar(restoreFocus: false);
        }

        // Set before presenting: showing the window can immediately raise
        // Deactivated (if activation is refused), and the handler needs to see
        // the bar as visible to be able to close it.
        IsBarVisible = true;
        _bar.Present();
    }

    public void CloseBar() => HideBar(restoreFocus: true);

    /// <summary>
    /// <paramref name="restoreFocus"/> hands the focus back to the app the bar
    /// opened over. That is right for an explicit dismissal (Esc, paste, copy)
    /// and wrong when the user is leaving for a *different* app — there we must
    /// not yank the focus away from wherever they just clicked.
    /// </summary>
    public void HideBar(bool restoreFocus)
    {
        if (!IsBarVisible) return;
        IsBarVisible = false;
        _hiddenAt = DateTime.UtcNow;
        ClosePreview();
        _bar?.HideBar();
        if (restoreFocus && _previous.IsAlive) WindowFocus.Activate(_previous.Handle);
    }

    /// <summary>Remember the window to paste back into — but never Clipwell
    /// itself (for example when re-showing the bar after a dialog).</summary>
    private void CapturePreviousWindow()
    {
        var foreground = WindowFocus.Current;
        if (foreground == IntPtr.Zero || WindowFocus.IsOurs(foreground)) return;
        _previous = WindowFocus.Describe(foreground);
    }

    // MARK: - IBarActions

    public string PreviousAppName => _previous.AppName ?? L.Get("fallback.app");

    public IntPtr PreviousWindowHandle => _previous.Handle;

    public bool IsPreviewOpen => _preview is not null;

    public void Paste(ClipboardItem item, bool asPlainText)
    {
        var written = ClipboardWriter.Write(item, _store, asPlainText);
        _store.Bump(item);                 // using an item moves it to the top
        HideBar(restoreFocus: true);

        if (!written)
        {
            Log.Write("nothing was pasted: the item could not be put on the clipboard.");
            return;
        }
        if (!_settings.AutoPaste) return;
        if (!_previous.IsAlive)
        {
            Log.Write("skipping the automatic paste: the target window is gone.");
            return;
        }

        CancelPendingPaste();
        _pasteAttempt = 0;
        _pasteTimer.Interval = FirstPasteDelay;
        _pasteTimer.Start();
    }

    /// <summary>
    /// Synthesise Ctrl+V into the target window. A heavy app (a browser, an
    /// IDE) can take a few dozen milliseconds to take the focus back after we
    /// hide, so this retries until it actually has it instead of firing once
    /// and dropping the keystroke into our own window.
    /// </summary>
    private void OnPasteTick(object? sender, EventArgs e)
    {
        if (IsBarVisible)
        {
            CancelPendingPaste();          // the bar reopened → abort
            return;
        }
        if (!_previous.IsAlive)
        {
            CancelPendingPaste();
            return;
        }

        var foreground = WindowFocus.Current;
        if (!IsPasteTarget(foreground))
        {
            if (++_pasteAttempt > MaxPasteAttempts)
            {
                CancelPendingPaste();
                Log.Write("gave up on the automatic paste: the target window never regained focus.");
                return;
            }
            // Nudge the target and try again.
            WindowFocus.Activate(_previous.Handle);
            _pasteTimer.Interval = PasteRetryDelay;
            return;
        }

        CancelPendingPaste();
        if (!KeyboardPaste.SendCtrlV()) ShowPasteBlockedHint();
    }

    /// <summary>
    /// Only paste into the window we took the focus from, or another window of
    /// the same app. Anything else means the user moved on, and pasting into a
    /// stranger's window would be worse than not pasting at all.
    /// </summary>
    private bool IsPasteTarget(IntPtr foreground)
    {
        if (foreground == IntPtr.Zero || WindowFocus.IsOurs(foreground)) return false;
        if (foreground == _previous.Handle) return true;

        Native.GetWindowThreadProcessId(foreground, out var candidate);
        Native.GetWindowThreadProcessId(_previous.Handle, out var target);
        return candidate != 0 && candidate == target;
    }

    private void CancelPendingPaste()
    {
        _pasteTimer.Stop();
        _pasteAttempt = 0;
    }

    /// <summary>Windows refuses synthetic input aimed at an elevated window, so
    /// explain it once rather than failing invisibly.</summary>
    private void ShowPasteBlockedHint()
    {
        if (_pasteHintShown) return;
        _pasteHintShown = true;
        _tray.ShowBalloon(L.Get("alert.paste_blocked.title"), L.Get("alert.paste_blocked.body"),
                          warning: true);
    }

    public void Copy(ClipboardItem item)
    {
        ClipboardWriter.Write(item, _store, asPlainText: false);
        _store.Bump(item);                 // copying from history bumps it too
        HideBar(restoreFocus: true);
    }

    public void Delete(ClipboardItem item)
    {
        // Remember where it sat so the selection lands on the neighbour that
        // takes its place — otherwise every Backspace would bounce back to the
        // first card.
        var visible = _ui.Filtered(_store);
        var index = -1;
        for (var i = 0; i < visible.Count; i++)
        {
            if (visible[i].Id != item.Id) continue;
            index = i;
            break;
        }

        _store.Delete(item);

        var remaining = _ui.Filtered(_store);
        if (index >= 0)
        {
            _ui.SelectAfterRemoval(index, remaining);
        }
        else
        {
            _ui.EnsureValidSelection(remaining);
        }
        _bar?.Refresh();
    }

    public void TogglePin(ClipboardItem item)
    {
        _store.TogglePin(item);
        _ui.EnsureValidSelection(_ui.Filtered(_store));
        _bar?.Refresh();
    }

    public void Rename(ClipboardItem item)
    {
        var wasVisible = IsBarVisible;
        HideBar(restoreFocus: false);
        var name = InputDialog.Ask(L.Get("dlg.rename"), item.CustomName ?? string.Empty, multiline: false);
        if (name is not null) _store.Rename(item, name);
        if (wasVisible) ShowBar();
    }

    public void Edit(ClipboardItem item)
    {
        if (item.Kind is not (ClipboardItemKind.Text or ClipboardItemKind.Link)) return;
        var wasVisible = IsBarVisible;
        HideBar(restoreFocus: false);
        var text = InputDialog.Ask(L.Get("dlg.edit"), item.Text ?? string.Empty, multiline: true);
        if (text is not null) _store.UpdateText(item, text);
        if (wasVisible) ShowBar();
    }

    public void NewTextItem()
    {
        var wasVisible = IsBarVisible;
        HideBar(restoreFocus: false);
        var text = InputDialog.Ask(L.Get("dlg.new_item"), string.Empty, multiline: true);
        if (!string.IsNullOrWhiteSpace(text))
        {
            _store.Add(ClipboardItem.Create(ClipboardItemKind.Text, text: text, sourceAppName: "Clipwell"));
        }
        if (wasVisible) ShowBar();
    }

    public void Preview(ClipboardItem item)
    {
        if (_preview is not null)
        {
            ClosePreview();
            return;
        }
        _preview = PreviewWindow.For(item, _store, _bar);
        _preview.Closed += (_, _) => _preview = null;
        _preview.PresentNear(_bar is null
            ? IntPtr.Zero
            : new System.Windows.Interop.WindowInteropHelper(_bar).Handle);
    }

    public void ClosePreview()
    {
        var preview = _preview;
        _preview = null;
        preview?.Close();
    }

    public void ShowSettings()
    {
        HideBar(restoreFocus: false);
        _settingsWindow ??= new SettingsWindow(_dataFolder, ClearHistory);
        WindowSupport.ShowInFront(_settingsWindow);
    }

    private void ClearHistory()
    {
        _store.ClearAll();
        _ui.EnsureValidSelection(_ui.Filtered(_store));
        _bar?.Refresh();
    }

    /// <summary>Always deferred: quitting disposes the message window, and the
    /// request can arrive from inside that window's own message hook.</summary>
    public void Quit() => Post(QuitNow);

    private void QuitNow()
    {
        Log.Write("quitting.");
        Dispose();
        Application.Current.Shutdown();
    }

    // MARK: - Teardown

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        SystemEvents.SessionEnding -= OnSessionEnding;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        _pruneTimer.Stop();
        _pasteTimer.Stop();

        _store.Flush();

        _monitor.Dispose();
        _hotKey.Dispose();
        _tray.Dispose();
        _messages.Message -= OnMessage;
        _messages.Dispose();
    }
}
