using System.Windows;
using System.Windows.Controls;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.App.Views;

public partial class SettingsWindow : Window
{
    private readonly IVaultService _vault;
    private readonly ApplicationSettingsService _appSettings;
    private readonly IAiCredentialExtractor _extractor;
    private readonly IWindowsHelloService _windowsHello;
    private bool _syncingApiKey;
    private bool _syncingBackupApiKey;
    private bool _syncingMasterPasswords;
    private bool _syncingHelloPassword;

    public SettingsWindow(
        IVaultService vault,
        ApplicationSettingsService appSettings,
        IAiCredentialExtractor extractor,
        IWindowsHelloService windowsHello)
    {
        InitializeComponent();
        _vault = vault;
        _appSettings = appSettings;
        _extractor = extractor;
        _windowsHello = windowsHello;
    }

    public bool ApplicationSettingsChanged { get; private set; }

    private async void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        var ai = await _vault.GetAiSettingsAsync();
        if (ai is not null)
        {
            EndpointBox.Text = ai.Endpoint;
            ModelBox.Text = ai.Model;
            ApiKeyBox.Password = ai.ApiKey;
            VisibleApiKeyBox.Text = ai.ApiKey;
            BackupEndpointBox.Text = ai.BackupEndpoint;
            BackupModelBox.Text = ai.BackupModel;
            BackupApiKeyBox.Password = ai.BackupApiKey;
            VisibleBackupApiKeyBox.Text = ai.BackupApiKey;
            TimeoutBox.Text = ai.TimeoutSeconds.ToString();
            CloudConsentBox.IsChecked = true;
        }

        var app = _appSettings.Load();
        QuickHotkeyBox.Text = app.QuickSearchHotkey;
        CaptureHotkeyBox.Text = app.CaptureHotkey;
        AutoLockBox.Text = app.AutoLockMinutes.ToString();
        await RefreshWindowsHelloStatusAsync();
    }

    private async void OnTestClick(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            var settings = ReadAiSettings();
            StatusText.Text = "正在发送虚拟测试图片…";
            var image = ImageUtilities.CreateSyntheticTestCredential();
            ExtractionResult result;
            try
            {
                result = await _extractor.ExtractAsync(image, settings);
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(image);
            }
            StatusText.Text = !string.IsNullOrWhiteSpace(result.ServiceName) ? $"连接成功：{result.ServiceName}" : "连接成功，模型返回了部分字段。";
            StatusText.Foreground = System.Windows.Media.Brushes.ForestGreen;
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async void OnSaveAiClick(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            await _vault.SaveAiSettingsAsync(ReadAiSettings());
            StatusText.Text = "AI 设置已加密保存。";
            StatusText.Foreground = System.Windows.Media.Brushes.ForestGreen;
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private void OnSaveAppClick(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            if (!int.TryParse(AutoLockBox.Text, out var minutes))
            {
                throw new ArgumentException("自动锁定时间必须是数字。");
            }

            _appSettings.Save(new ApplicationSettings(QuickHotkeyBox.Text.Trim(), CaptureHotkeyBox.Text.Trim(), minutes));
            ApplicationSettingsChanged = true;
            StatusText.Text = "应用设置已保存。";
            StatusText.Foreground = System.Windows.Media.Brushes.ForestGreen;
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async void OnChangePasswordClick(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            if (NewPasswordBox.Password != ConfirmNewPasswordBox.Password)
            {
                throw new ArgumentException("两次输入的新主密码不一致。");
            }

            await _vault.ChangeMasterPasswordAsync(OldPasswordBox.Password, NewPasswordBox.Password);
            _windowsHello.Disable();
            OldPasswordBox.Clear();
            NewPasswordBox.Clear();
            ConfirmNewPasswordBox.Clear();
            VisibleOldPasswordBox.Clear();
            VisibleNewPasswordBox.Clear();
            VisibleConfirmNewPasswordBox.Clear();
            StatusText.Text = "主密码已更改；旧备份仍需使用旧主密码，PIN 解锁已关闭。";
            StatusText.Foreground = System.Windows.Media.Brushes.ForestGreen;
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private AiProviderSettings ReadAiSettings()
    {
        if (CloudConsentBox.IsChecked != true)
        {
            throw new InvalidOperationException("请先确认原始截图会发送给 AI 服务。 ");
        }

        if (!int.TryParse(TimeoutBox.Text, out var timeout))
        {
            throw new ArgumentException("超时时间必须是数字。");
        }

        return new AiProviderSettings(
            EndpointBox.Text.Trim(),
            ModelBox.Text.Trim(),
            ApiKeyBox.Password,
            timeout,
            BackupEndpointBox.Text.Trim(),
            BackupModelBox.Text.Trim(),
            BackupApiKeyBox.Password);
    }

    private void ShowError(string message)
    {
        StatusText.Text = message;
        StatusText.Foreground = System.Windows.Media.Brushes.Firebrick;
    }

    private void OnRevealApiKeyChecked(object sender, RoutedEventArgs eventArgs)
    {
        VisibleApiKeyBox.Text = ApiKeyBox.Password;
        ApiKeyBox.Visibility = Visibility.Collapsed;
        VisibleApiKeyBox.Visibility = Visibility.Visible;
        VisibleApiKeyBox.Focus();
        VisibleApiKeyBox.CaretIndex = VisibleApiKeyBox.Text.Length;
    }

    private void OnRevealApiKeyUnchecked(object sender, RoutedEventArgs eventArgs)
    {
        ApiKeyBox.Password = VisibleApiKeyBox.Text;
        VisibleApiKeyBox.Visibility = Visibility.Collapsed;
        ApiKeyBox.Visibility = Visibility.Visible;
        ApiKeyBox.Focus();
    }

    private void OnApiKeyPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingApiKey) return;
        _syncingApiKey = true;
        VisibleApiKeyBox.Text = ApiKeyBox.Password;
        _syncingApiKey = false;
    }

    private void OnVisibleApiKeyChanged(object sender, System.Windows.Controls.TextChangedEventArgs eventArgs)
    {
        if (_syncingApiKey) return;
        _syncingApiKey = true;
        ApiKeyBox.Password = VisibleApiKeyBox.Text;
        _syncingApiKey = false;
    }

    private void OnRevealBackupApiKeyChecked(object sender, RoutedEventArgs eventArgs)
    {
        VisibleBackupApiKeyBox.Text = BackupApiKeyBox.Password;
        BackupApiKeyBox.Visibility = Visibility.Collapsed;
        VisibleBackupApiKeyBox.Visibility = Visibility.Visible;
        VisibleBackupApiKeyBox.Focus();
        VisibleBackupApiKeyBox.CaretIndex = VisibleBackupApiKeyBox.Text.Length;
    }

    private void OnRevealBackupApiKeyUnchecked(object sender, RoutedEventArgs eventArgs)
    {
        BackupApiKeyBox.Password = VisibleBackupApiKeyBox.Text;
        VisibleBackupApiKeyBox.Visibility = Visibility.Collapsed;
        BackupApiKeyBox.Visibility = Visibility.Visible;
        BackupApiKeyBox.Focus();
    }

    private void OnBackupApiKeyPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingBackupApiKey) return;
        _syncingBackupApiKey = true;
        VisibleBackupApiKeyBox.Text = BackupApiKeyBox.Password;
        _syncingBackupApiKey = false;
    }

    private void OnVisibleBackupApiKeyChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (_syncingBackupApiKey) return;
        _syncingBackupApiKey = true;
        BackupApiKeyBox.Password = VisibleBackupApiKeyBox.Text;
        _syncingBackupApiKey = false;
    }

    private async void OnEnableWindowsHelloClick(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            if (!await _vault.VerifyMasterPasswordAsync(HelloPasswordBox.Password))
            {
                throw new UnauthorizedAccessException("当前主密码不正确。");
            }

            await _windowsHello.EnableAsync(HelloPasswordBox.Password);
            HelloPasswordBox.Clear();
            VisibleHelloPasswordBox.Clear();
            await RefreshWindowsHelloStatusAsync();
            StatusText.Text = "Windows Hello / PIN 解锁已启用。";
            StatusText.Foreground = System.Windows.Media.Brushes.ForestGreen;
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async void OnDisableWindowsHelloClick(object sender, RoutedEventArgs eventArgs)
    {
        _windowsHello.Disable();
        await RefreshWindowsHelloStatusAsync();
        StatusText.Text = "Windows Hello / PIN 解锁已关闭。";
        StatusText.Foreground = System.Windows.Media.Brushes.ForestGreen;
    }

    private async Task RefreshWindowsHelloStatusAsync()
    {
        var available = await _windowsHello.IsAvailableAsync();
        EnableWindowsHelloButton.IsEnabled = available;
        DisableWindowsHelloButton.IsEnabled = _windowsHello.IsConfigured;
        WindowsHelloStatusText.Text = !available
            ? "此电脑尚未配置可用的 Windows Hello 或 PIN。"
            : _windowsHello.IsConfigured
                ? "已启用，可在锁定页使用系统 PIN / Windows Hello 解锁。"
                : "未启用。";
    }

    private void OnRevealHelloPasswordChecked(object sender, RoutedEventArgs eventArgs)
    {
        VisibleHelloPasswordBox.Text = HelloPasswordBox.Password;
        HelloPasswordBox.Visibility = Visibility.Collapsed;
        VisibleHelloPasswordBox.Visibility = Visibility.Visible;
        VisibleHelloPasswordBox.Focus();
        VisibleHelloPasswordBox.CaretIndex = VisibleHelloPasswordBox.Text.Length;
    }

    private void OnRevealHelloPasswordUnchecked(object sender, RoutedEventArgs eventArgs)
    {
        HelloPasswordBox.Password = VisibleHelloPasswordBox.Text;
        VisibleHelloPasswordBox.Visibility = Visibility.Collapsed;
        HelloPasswordBox.Visibility = Visibility.Visible;
        HelloPasswordBox.Focus();
    }

    private void OnHelloPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingHelloPassword) return;
        _syncingHelloPassword = true;
        VisibleHelloPasswordBox.Text = HelloPasswordBox.Password;
        _syncingHelloPassword = false;
    }

    private void OnVisibleHelloPasswordChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (_syncingHelloPassword) return;
        _syncingHelloPassword = true;
        HelloPasswordBox.Password = VisibleHelloPasswordBox.Text;
        _syncingHelloPassword = false;
    }

    private void OnShowMasterPasswordsChanged(object sender, RoutedEventArgs eventArgs)
    {
        var show = ShowMasterPasswordsBox.IsChecked == true;
        OldPasswordBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        NewPasswordBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        ConfirmNewPasswordBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        VisibleOldPasswordBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        VisibleNewPasswordBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        VisibleConfirmNewPasswordBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        if (show)
        {
            VisibleOldPasswordBox.Focus();
            VisibleOldPasswordBox.CaretIndex = VisibleOldPasswordBox.Text.Length;
        }
        else
        {
            OldPasswordBox.Focus();
        }
    }

    private void OnMasterPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingMasterPasswords) return;
        _syncingMasterPasswords = true;
        if (ReferenceEquals(sender, OldPasswordBox)) VisibleOldPasswordBox.Text = OldPasswordBox.Password;
        if (ReferenceEquals(sender, NewPasswordBox)) VisibleNewPasswordBox.Text = NewPasswordBox.Password;
        if (ReferenceEquals(sender, ConfirmNewPasswordBox)) VisibleConfirmNewPasswordBox.Text = ConfirmNewPasswordBox.Password;
        _syncingMasterPasswords = false;
    }

    private void OnVisibleMasterPasswordChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (_syncingMasterPasswords) return;
        _syncingMasterPasswords = true;
        if (ReferenceEquals(sender, VisibleOldPasswordBox)) OldPasswordBox.Password = VisibleOldPasswordBox.Text;
        if (ReferenceEquals(sender, VisibleNewPasswordBox)) NewPasswordBox.Password = VisibleNewPasswordBox.Text;
        if (ReferenceEquals(sender, VisibleConfirmNewPasswordBox)) ConfirmNewPasswordBox.Password = VisibleConfirmNewPasswordBox.Text;
        _syncingMasterPasswords = false;
    }
}
