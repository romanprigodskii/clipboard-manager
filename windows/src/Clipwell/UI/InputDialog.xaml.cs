using System.Windows;
using System.Windows.Input;
using Clipwell.Core;

namespace Clipwell.UI;

/// <summary>Rename / Edit / New item. Single-line or multi-line, matching the
/// accessory fields the Mac build puts in an NSAlert.</summary>
public partial class InputDialog : Window
{
    private string? _value;

    private InputDialog()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowSupport.Prepare(this);
        WindowSupport.CenterOnActiveMonitor(this);
    }

    /// <summary>Returns the entered text, or null when cancelled.</summary>
    internal static string? Ask(string prompt, string initial, bool multiline)
    {
        var dialog = new InputDialog
        {
            Title = prompt,
        };
        dialog.PromptText.Text = prompt;
        dialog.Editor.Text = initial;

        if (multiline)
        {
            dialog.Editor.AcceptsReturn = true;
            dialog.Editor.TextWrapping = TextWrapping.Wrap;
            dialog.Editor.VerticalContentAlignment = VerticalAlignment.Top;
            dialog.Editor.Height = 220;
            dialog.HintText.Text = L.IsRussian
                ? "Ctrl+Enter — сохранить, Esc — отмена"
                : "Ctrl+Enter to save, Esc to cancel";
            dialog.HintText.Visibility = Visibility.Visible;
        }

        dialog.Loaded += (_, _) =>
        {
            dialog.Editor.Focus();
            dialog.Editor.CaretIndex = dialog.Editor.Text.Length;
            dialog.Editor.SelectAll();
        };

        dialog.ShowDialog();
        return dialog._value;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        // In a multi-line editor Enter has to insert a newline, so Ctrl+Enter
        // is what accepts.
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Accept();
            e.Handled = true;
        }
    }

    private void OnOk(object sender, RoutedEventArgs e) => Accept();

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        _value = null;
        Close();
    }

    private void Accept()
    {
        _value = Editor.Text;
        Close();
    }
}
