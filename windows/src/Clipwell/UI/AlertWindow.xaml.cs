using System.Windows;

namespace Clipwell.UI;

/// <summary>
/// The app's own message box: the same chrome, fonts and dark-mode palette as
/// the rest of Clipwell, which MessageBox cannot do.
/// </summary>
public partial class AlertWindow : Window
{
    private bool _result;

    private AlertWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowSupport.Prepare(this);
        WindowSupport.CenterOnActiveMonitor(this);
    }

    /// <summary>Returns true when the primary button was chosen.</summary>
    internal static bool Show(string title, string body, string primary, string? secondary = null)
    {
        var window = new AlertWindow();
        window.Title = Str.AppName;
        window.TitleText.Text = title;
        window.BodyText.Text = body;
        window.PrimaryButton.Content = primary;
        if (secondary is not null)
        {
            window.SecondaryButton.Content = secondary;
            window.SecondaryButton.Visibility = Visibility.Visible;
        }
        // Shown modally so it cannot be lost behind another window, and the
        // caller can act on the answer.
        window.ShowDialog();
        return window._result;
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        // A single-button alert has no IsCancel button, so Esc would do nothing.
        if (e.Key != System.Windows.Input.Key.Escape) return;
        _result = false;
        Close();
        e.Handled = true;
    }

    private void OnPrimary(object sender, RoutedEventArgs e)
    {
        _result = true;
        Close();
    }

    private void OnSecondary(object sender, RoutedEventArgs e)
    {
        _result = false;
        Close();
    }
}
