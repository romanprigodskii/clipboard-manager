using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Clipwell.Core;
using Clipwell.Interop;

namespace Clipwell.UI;

public partial class BarWindow : Window
{
    /// <summary>Header (40) + divider (1) + the card row with its padding.
    /// Must match what the layout below adds up to, or cards get clipped.</summary>
    internal const double BarHeight = 302;

    /// <summary>Card ring width plus its right margin — the horizontal step
    /// between two cards. Fixed-size cards mean the scroll position for any
    /// index is arithmetic, with no visual measuring.</summary>
    private const double CardStep = 257;
    private const double CardWidth = 246;
    private const double ListPadding = 18;

    private static readonly DependencyProperty ScrollOffsetProperty = DependencyProperty.Register(
        "ScrollOffset", typeof(double), typeof(BarWindow), new PropertyMetadata(0.0, OnScrollOffsetChanged));

    private readonly ClipboardStore _store;
    private readonly SearchState _ui;
    private readonly IBarActions _actions;
    private readonly DispatcherTimer _timeRefresh;

    private List<CardVm> _cards = new();
    private Dictionary<Guid, CardVm> _byId = new();
    private ScrollViewer? _scroll;
    private bool _syncingSelection;
    private bool _hasBackdrop;

    internal BarWindow(ClipboardStore store, SearchState ui, IBarActions actions)
    {
        _store = store;
        _ui = ui;
        _actions = actions;

        InitializeComponent();

        // "2 minutes ago" would otherwise freeze at whatever it said when the
        // bar opened.
        _timeRefresh = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(30),
        };
        _timeRefresh.Tick += (_, _) =>
        {
            foreach (var card in _cards) card.RefreshTime();
        };

        Theme.Changed += ApplyBackdrop;
    }

    /// <summary>Raised when the user clicked into another app — the signal to
    /// close the bar without stealing the focus back.</summary>
    internal event Action? Dismissed;

    // MARK: - Window plumbing

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        System.Windows.Interop.HwndSource.FromHwnd(handle)?.AddHook(WndProc);
        Backdrop.MakeToolWindow(handle);
        // Square corners: the bar is flush with the bottom edge and spans the
        // full width, so rounded corners would just clip the content.
        Backdrop.SetCorners(handle, Native.DWMWCP_DONOTROUND);
        ApplyBackdrop();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Dragged (or placed) onto a monitor with a different scale: WPF
        // rescales the content, and the bar has to be re-measured in the new
        // monitor's device pixels or it ends up the wrong height.
        if (msg == Native.WM_DPICHANGED && IsVisible)
        {
            Dispatcher.BeginInvoke(new Action(Reposition), DispatcherPriority.Input);
        }
        return IntPtr.Zero;
    }

    private void ApplyBackdrop()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        _hasBackdrop = Backdrop.Apply(handle, Theme.IsDark);
        // With no blur to sit on, transparent pixels would render black.
        Root.SetResourceReference(Border.BackgroundProperty,
                                  _hasBackdrop ? "Bar.Overlay" : "Bar.BackgroundOpaque");
    }

    /// <summary>Alt+F4 (or anything else asking us to close) hides the bar —
    /// destroying the window would throw away its state and the handle the
    /// placement code works with.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
        base.OnClosing(e);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!IsVisible) return;

        // Our own windows (preview, settings, a dialog, the tray menu) take
        // activation legitimately — only a *foreign* window means the user has
        // moved on. Checked one dispatcher turn later, because at this moment
        // Windows has not installed the new foreground window yet.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsVisible) return;
            var foreground = WindowFocus.Current;
            if (foreground != IntPtr.Zero && WindowFocus.IsOurs(foreground)) return;
            Dismissed?.Invoke();
        }), DispatcherPriority.Background);
    }

    // MARK: - Show / hide

    internal void Present()
    {
        Refresh();

        var monitor = BarPlacement.ActiveMonitor(_actions.PreviousWindowHandle);
        var geometry = BarPlacement.ForMonitor(monitor, BarHeight);

        // Set the size in DIPs first so WPF's idea of the window matches the
        // device pixels we are about to ask for; otherwise a DPI change on the
        // way to another monitor makes the two fight.
        Width = geometry.WidthDip;
        Height = geometry.HeightDip;

        // Create the window without showing it, so it can be put in place
        // *before* its first paint — otherwise reopening it on another monitor
        // flashes at the old position first.
        var handle = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        Native.SetWindowPos(handle, Native.HWND_TOPMOST, geometry.X, geometry.Y,
                            geometry.WidthPx, geometry.HeightPx, Native.SWP_NOACTIVATE);

        Show();

        // Again after Show(): WPF re-applies its own cached position when a
        // window is shown.
        Native.SetWindowPos(handle, Native.HWND_TOPMOST, geometry.X, geometry.Y,
                            geometry.WidthPx, geometry.HeightPx, Native.SWP_SHOWWINDOW);

        Activate();
        // A tray-driven app is often not the foreground process, and a plain
        // Activate() is then refused — this is the same fight the Mac build has
        // with cooperative activation.
        WindowFocus.Activate(handle);
        Keyboard.Focus(this);

        UpdateHeader();
        ScrollToSelection(animate: false);
        _timeRefresh.Start();

        // One deferred retry: Windows can refuse the first SetForegroundWindow
        // when the app that just had the focus still holds the foreground lock,
        // and a bar without keyboard focus swallows nothing and types nowhere.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsVisible) return;
            var again = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (again == IntPtr.Zero || WindowFocus.Current == again) return;
            WindowFocus.Activate(again);
            Keyboard.Focus(this);
        }), DispatcherPriority.Input);
    }

    internal void HideBar()
    {
        _timeRefresh.Stop();
        Hide();
    }

    /// <summary>Re-places the bar after the display layout or its DPI changed
    /// under it.</summary>
    internal void Reposition()
    {
        if (!IsVisible) return;
        var monitor = BarPlacement.ActiveMonitor(_actions.PreviousWindowHandle);
        var geometry = BarPlacement.ForMonitor(monitor, BarHeight);
        Width = geometry.WidthDip;
        Height = geometry.HeightDip;
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Native.SetWindowPos(handle, Native.HWND_TOPMOST, geometry.X, geometry.Y,
                            geometry.WidthPx, geometry.HeightPx, Native.SWP_SHOWWINDOW);
    }

    // MARK: - Content

    /// <summary>
    /// Rebuilds the visible cards. View models are reused per item id, so a
    /// capture or a reorder does not re-decode thumbnails or drop the card the
    /// user is looking at.
    /// </summary>
    internal void Refresh()
    {
        var items = _ui.Filtered(_store);
        var pasteLabel = L.Format("ctx.paste_into", _actions.PreviousAppName);

        var cards = new List<CardVm>(items.Count);
        var byId = new Dictionary<Guid, CardVm>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (_byId.TryGetValue(item.Id, out var existing))
            {
                existing.Update(item, i + 1, pasteLabel);
                cards.Add(existing);
                byId[item.Id] = existing;
            }
            else
            {
                var card = new CardVm(item, i + 1, _store, pasteLabel);
                cards.Add(card);
                byId[item.Id] = card;
            }
        }

        _cards = cards;
        _byId = byId;

        // One reset instead of hundreds of collection notifications; with
        // virtualization only the visible cards are realised.
        _syncingSelection = true;
        Cards.ItemsSource = _cards;
        _syncingSelection = false;

        _ui.EnsureValidSelection(items);
        SyncSelection();
        UpdateHeader();
    }

    private void SyncSelection()
    {
        _syncingSelection = true;
        try
        {
            Cards.SelectedItem = _ui.SelectedId is null
                ? null
                : _cards.FirstOrDefault(card => card.Id == _ui.SelectedId);
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private void UpdateHeader()
    {
        var searching = _ui.Query.Length > 0;
        var active = searching || _ui.Focus == SearchState.FocusTarget.Search;
        var results = _ui.Filtered(_store).Count;

        QueryText.Text = searching ? _ui.Query : Str.BarPlaceholder;
        QueryText.SetResourceReference(ForegroundProperty, searching ? "Text.Primary" : "Text.Secondary");
        QueryText.MaxWidth = searching ? 240 : 300;

        SetCaretVisible(_ui.Focus == SearchState.FocusTarget.Search);

        ResultCount.Text = "· " + Plural.Results(results);
        ResultCount.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;

        SearchBox.SetResourceReference(Border.BackgroundProperty,
                                       active ? "Field.BackgroundActive" : "Field.Background");
        SearchBox.SetResourceReference(Border.BorderBrushProperty, active ? "Accent.Outline" : "Separator");
        SearchGlyph.SetResourceReference(ForegroundProperty, active ? "Accent.Brush" : "Text.Secondary");

        DeleteHint.Visibility = _ui.Focus == SearchState.FocusTarget.List && _ui.SelectedId is not null && results > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        var empty = results == 0;
        Cards.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        EmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (!empty) return;

        EmptyGlyph.Text = searching ? "" : "";
        EmptyTitle.Text = searching ? Str.BarNoResults : Str.BarEmpty;
        EmptyDetail.Text = searching ? L.Format("bar.query", _ui.Query) : string.Empty;
        EmptyDetail.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The caret marks where the keystrokes go: it blinks only while the query
    /// has focus, so "Backspace edits the query" versus "Backspace deletes the
    /// card" is visible rather than something to remember.
    /// </summary>
    private void SetCaretVisible(bool visible)
    {
        var already = Caret.Visibility == Visibility.Visible;
        if (visible == already) return;

        Caret.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible)
        {
            Caret.BeginAnimation(OpacityProperty, null);
            Caret.Opacity = 1;
            return;
        }

        Caret.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.55))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        });
    }

    // MARK: - Scrolling

    private static void OnScrollOffsetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BarWindow window) window.FindScrollViewer()?.ScrollToHorizontalOffset((double)e.NewValue);
    }

    private void ScrollToSelection(bool animate)
    {
        var scroll = FindScrollViewer();
        if (scroll is null || scroll.ViewportWidth <= 0) return;

        var index = _cards.FindIndex(card => card.Id == _ui.SelectedId);
        if (index < 0) return;

        var target = index * CardStep + CardWidth / 2 - scroll.ViewportWidth / 2 + ListPadding;
        target = Math.Max(0, Math.Min(target, Math.Max(0, scroll.ExtentWidth - scroll.ViewportWidth)));

        BeginAnimation(ScrollOffsetProperty, null);   // drop any animation in flight
        if (!animate || Math.Abs(scroll.HorizontalOffset - target) < 1)
        {
            scroll.ScrollToHorizontalOffset(target);
            return;
        }

        var animation = new DoubleAnimation(scroll.HorizontalOffset, target,
                                            TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        animation.Completed += (_, _) => scroll.ScrollToHorizontalOffset(target);
        BeginAnimation(ScrollOffsetProperty, animation);
    }

    private ScrollViewer? FindScrollViewer()
    {
        if (_scroll is not null) return _scroll;
        _scroll = FindDescendant<ScrollViewer>(Cards);
        return _scroll;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    // MARK: - Keyboard

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;

        var items = _ui.Filtered(_store);
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        // The preview is modal-ish: Esc and Space close it first.
        if (_actions.IsPreviewOpen && e.Key is Key.Escape or Key.Space)
        {
            _actions.ClosePreview();
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                if (_ui.Query.Length > 0)
                {
                    ClearSearch();
                }
                else
                {
                    _actions.CloseBar();
                }
                e.Handled = true;
                return;

            case Key.Left:
                // Arrows mean "I'm picking a card" — Backspace now deletes.
                _ui.Focus = SearchState.FocusTarget.List;
                _ui.Move(-1, items);
                AfterSelectionChanged();
                e.Handled = true;
                return;

            case Key.Right:
                _ui.Focus = SearchState.FocusTarget.List;
                _ui.Move(1, items);
                AfterSelectionChanged();
                e.Handled = true;
                return;

            case Key.Up:
            case Key.Down:
            case Key.Tab:
            case Key.Home:
            case Key.End:
            case Key.PageUp:
            case Key.PageDown:
                e.Handled = true;
                return;

            case Key.Enter:
                if (_ui.SelectedItem(items) is { } toPaste) _actions.Paste(toPaste, shift);
                e.Handled = true;
                return;

            case Key.Space:
                if (_ui.SelectedItem(items) is { } toPreview) _actions.Preview(toPreview);
                e.Handled = true;
                return;

            // Backspace deletes the selected card. While the user is typing a
            // query it edits the query instead (deleting a card mid-search
            // would be a nasty surprise); Ctrl+Backspace always deletes.
            case Key.Back:
                if (ctrl || _ui.Focus == SearchState.FocusTarget.List)
                {
                    if (_ui.SelectedItem(items) is { } toDelete) _actions.Delete(toDelete);
                }
                else if (_ui.Query.Length > 0)
                {
                    _ui.Query = _ui.Query.Substring(0, _ui.Query.Length - 1);
                    _ui.SelectFirst(_ui.Filtered(_store));
                    Refresh();
                    ScrollToSelection(animate: false);
                }
                e.Handled = true;
                return;

            // Delete never types, so it always deletes.
            case Key.Delete:
                if (_ui.SelectedItem(items) is { } toForwardDelete) _actions.Delete(toForwardDelete);
                e.Handled = true;
                return;
        }

        if (!ctrl) return;   // let PreviewTextInput handle typing

        switch (e.Key)
        {
            case Key.Q:
                _actions.Quit();
                e.Handled = true;
                return;
            case Key.W:
                _actions.CloseBar();
                e.Handled = true;
                return;
            case Key.N:
                _actions.NewTextItem();
                e.Handled = true;
                return;
            case Key.C:
                if (_ui.SelectedItem(items) is { } toCopy) _actions.Copy(toCopy);
                e.Handled = true;
                return;
            case Key.E:
                if (_ui.SelectedItem(items) is { } toEdit) _actions.Edit(toEdit);
                e.Handled = true;
                return;
            case Key.R:
                if (_ui.SelectedItem(items) is { } toRename) _actions.Rename(toRename);
                e.Handled = true;
                return;
            case Key.OemComma:
                _actions.ShowSettings();
                e.Handled = true;
                return;
        }

        var digit = DigitFor(e.Key);
        if (digit is null) return;
        var index = digit.Value - 1;
        if (index >= 0 && index < items.Count) _actions.Paste(items[index], shift);
        e.Handled = true;
    }

    private static int? DigitFor(Key key) => key switch
    {
        Key.D1 or Key.NumPad1 => 1,
        Key.D2 or Key.NumPad2 => 2,
        Key.D3 or Key.NumPad3 => 3,
        Key.D4 or Key.NumPad4 => 4,
        Key.D5 or Key.NumPad5 => 5,
        Key.D6 or Key.NumPad6 => 6,
        Key.D7 or Key.NumPad7 => 7,
        Key.D8 or Key.NumPad8 => 8,
        Key.D9 or Key.NumPad9 => 9,
        _ => null,
    };

    /// <summary>
    /// Type-to-search. Using TextInput rather than raw key codes is what makes
    /// this work under any keyboard layout — Cyrillic included — without
    /// mapping a single virtual key.
    /// </summary>
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (e.Handled) return;
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;

        var text = e.Text;
        if (string.IsNullOrEmpty(text)) return;

        var added = false;
        foreach (var character in text)
        {
            if (char.IsControl(character)) continue;
            _ui.Query += character;
            added = true;
        }
        if (!added) return;

        // Typing hands focus to the query, so the next Backspace fixes a typo
        // instead of deleting the card under the selection.
        _ui.Focus = SearchState.FocusTarget.Search;
        _ui.SelectFirst(_ui.Filtered(_store));
        Refresh();
        ScrollToSelection(animate: false);
        e.Handled = true;
    }

    private void ClearSearch()
    {
        _ui.Query = string.Empty;
        _ui.Focus = SearchState.FocusTarget.List;
        _ui.SelectFirst(_ui.Filtered(_store));
        Refresh();
        ScrollToSelection(animate: false);
    }

    private void AfterSelectionChanged()
    {
        SyncSelection();
        UpdateHeader();
        ScrollToSelection(animate: true);
    }

    // MARK: - Mouse

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection) return;
        if (Cards.SelectedItem is not CardVm card) return;
        // Picking a card with the mouse is the same intent as arrowing to it.
        _ui.Focus = SearchState.FocusTarget.List;
        _ui.SelectedId = card.Id;
        UpdateHeader();
        ScrollToSelection(animate: true);
    }

    private void OnCardDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: CardVm card }) return;
        _actions.Paste(card.Item, asPlainText: false);
        e.Handled = true;
    }

    private void OnSearchBoxClick(object sender, MouseButtonEventArgs e)
    {
        _ui.Focus = SearchState.FocusTarget.Search;
        UpdateHeader();
        e.Handled = true;
    }

    private void OnClearSearch(object sender, RoutedEventArgs e) => ClearSearch();

    private void OnNewItem(object sender, RoutedEventArgs e) => _actions.NewTextItem();

    private void OnSettings(object sender, RoutedEventArgs e) => _actions.ShowSettings();

    // MARK: - Context menu

    private static CardVm? CardOf(object sender) =>
        (sender as FrameworkElement)?.DataContext as CardVm;

    private void OnMenuPaste(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.Paste(card.Item, asPlainText: false);
    }

    private void OnMenuPastePlain(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.Paste(card.Item, asPlainText: true);
    }

    private void OnMenuCopy(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.Copy(card.Item);
    }

    private void OnMenuEdit(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.Edit(card.Item);
    }

    private void OnMenuRename(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.Rename(card.Item);
    }

    private void OnMenuPin(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.TogglePin(card.Item);
    }

    private void OnMenuPreview(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.Preview(card.Item);
    }

    private void OnMenuDelete(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card) _actions.Delete(card.Item);
    }
}
