using System.Windows;
using System.Windows.Input;

namespace Clipwave.App.Views;

/// <summary>Themed replacement for MessageBox: confirmation and single-line input.</summary>
public partial class PromptDialog : Window
{
    public PromptDialog(string title, string message, string? initialText = null, bool danger = false, string confirmLabel = "Confirmar")
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmLabel;

        if (danger)
        {
            ConfirmButton.Style = (Style)FindResource("DangerButton");
        }

        if (initialText is not null)
        {
            InputBox.Text = initialText;
            InputBox.Visibility = Visibility.Visible;
        }

        Loaded += (_, _) =>
        {
            if (InputBox.Visibility == Visibility.Visible)
            {
                InputBox.Focus();
                InputBox.SelectAll();
            }
            else
            {
                ConfirmButton.Focus();
            }
        };
    }

    public string Input => InputBox.Text;

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
        }
        else if (e.Key == Key.Enter)
        {
            DialogResult = true;
        }
    }
}
