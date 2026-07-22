using System.Windows;

namespace PasswordAssistant.App.Views;

public partial class PasswordPromptWindow : Window
{
    private bool _syncingPassword;

    public PasswordPromptWindow(string prompt)
    {
        InitializeComponent();
        PromptText.Text = prompt;
        Loaded += (_, _) => PasswordInput.Focus();
    }

    public string Password => PasswordInput.Password;

    private void OnConfirmClick(object sender, RoutedEventArgs eventArgs)
    {
        if (PasswordInput.Password.Length == 0)
        {
            return;
        }
        DialogResult = true;
    }

    private void OnShowPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        var show = ShowPasswordBox.IsChecked == true;
        PasswordInput.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        VisiblePasswordInput.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            VisiblePasswordInput.Focus();
            VisiblePasswordInput.CaretIndex = VisiblePasswordInput.Text.Length;
        }
        else
        {
            PasswordInput.Focus();
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingPassword) return;
        _syncingPassword = true;
        VisiblePasswordInput.Text = PasswordInput.Password;
        _syncingPassword = false;
    }

    private void OnVisiblePasswordChanged(object sender, System.Windows.Controls.TextChangedEventArgs eventArgs)
    {
        if (_syncingPassword) return;
        _syncingPassword = true;
        PasswordInput.Password = VisiblePasswordInput.Text;
        _syncingPassword = false;
    }
}
