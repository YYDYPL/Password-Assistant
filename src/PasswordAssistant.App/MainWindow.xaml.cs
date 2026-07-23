using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;
using PasswordAssistant.App.ViewModels;
using PasswordAssistant.App.Views;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace PasswordAssistant.App;

public partial class MainWindow : Window
{
    private readonly IVaultService _vault;
    private readonly IQuickSearchService _search;
    private readonly IScreenCaptureService _capture;
    private readonly IAiCredentialExtractor _extractor;
    private readonly ISecureClipboardService _clipboard;
    private readonly ApplicationSettingsService _settingsService;
    private readonly GlobalHotkeyService _hotkeys;
    private readonly IWindowsHelloService _windowsHello;
    private readonly IBrowserCsvImportService _browserImport;
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _idleTimer;
    private ApplicationSettings _settings;
    private DateTimeOffset _lastActivity = DateTimeOffset.UtcNow;
    private bool _isSetup;
    private bool _allowClose;
    private bool _captureInProgress;
    private bool _syncingMasterPassword;

    public MainWindow(
        IVaultService vault,
        IQuickSearchService search,
        IScreenCaptureService capture,
        IAiCredentialExtractor extractor,
        ISecureClipboardService clipboard,
        ApplicationSettingsService settingsService,
        GlobalHotkeyService hotkeys,
        IWindowsHelloService windowsHello,
        IBrowserCsvImportService browserImport,
        IWebsiteIconService websiteIcons)
    {
        InitializeComponent();
        _vault = vault;
        _search = search;
        _capture = capture;
        _extractor = extractor;
        _clipboard = clipboard;
        _settingsService = settingsService;
        _hotkeys = hotkeys;
        _windowsHello = windowsHello;
        _browserImport = browserImport;
        _settings = settingsService.Load();
        _viewModel = new MainViewModel(vault, search, websiteIcons);
        DataContext = _viewModel;
        _vault.StateChanged += OnVaultStateChanged;
        _hotkeys.QuickSearchRequested += (_, _) => Dispatcher.Invoke(ShowQuickSearch);
        _hotkeys.CaptureRequested += (_, _) => Dispatcher.Invoke(() => _ = CaptureAndImportAsync());
        InputManager.Current.PreProcessInput += OnPreProcessInput;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        _idleTimer = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, OnIdleTimerTick, Dispatcher);
        _idleTimer.Start();
    }

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        Topmost = true;
        Topmost = false;
    }

    public void LockVault()
    {
        Dispatcher.Invoke(() =>
        {
            _clipboard.ClearOwnedContent();
            _vault.Lock();
            ShowAndActivate();
        });
    }

    public void AllowClose() => _allowClose = true;

    private async void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            _isSetup = !await _vault.IsInitializedAsync();
            ConfigureLockScreen();
            LockOverlay.Visibility = Visibility.Visible;
            VaultContent.IsEnabled = false;
            await RefreshWindowsHelloButtonAsync();
            FocusMasterPassword();
        }
        catch (Exception exception)
        {
            LockError.Text = $"无法打开保险库：{exception.Message}";
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs eventArgs) => AttachHotkeys();

    private async void OnUnlockClick(object sender, RoutedEventArgs eventArgs) => await UnlockOrCreateAsync();

    private async void OnWindowsHelloUnlockClick(object sender, RoutedEventArgs eventArgs)
    {
        WindowsHelloUnlockButton.IsEnabled = false;
        LockError.Text = string.Empty;
        try
        {
            var credential = await _windowsHello.RequestCredentialAsync();
            if (credential.Status != WindowsHelloCredentialStatus.Verified || credential.MasterPassword is null)
            {
                LockError.Text = credential.Message;
                return;
            }

            if (!await _vault.UnlockAsync(credential.MasterPassword))
            {
                _windowsHello.Disable();
                WindowsHelloUnlockButton.Visibility = Visibility.Collapsed;
                LockError.Text = "PIN 解锁绑定已失效，请使用主密码解锁后重新启用。";
                return;
            }

            ShowUnlocked();
        }
        catch (Exception exception)
        {
            LockError.Text = exception.Message;
        }
        finally
        {
            WindowsHelloUnlockButton.IsEnabled = true;
        }
    }

    private async void OnMasterPasswordKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Enter)
        {
            eventArgs.Handled = true;
            await UnlockOrCreateAsync();
        }
    }

    private async Task UnlockOrCreateAsync()
    {
        UnlockButton.IsEnabled = false;
        LockError.Text = string.Empty;
        try
        {
            if (_isSetup)
            {
                if (MasterPasswordBox.Password != ConfirmPasswordBox.Password)
                {
                    throw new ArgumentException("两次输入的主密码不一致。");
                }
                await _vault.InitializeAsync(MasterPasswordBox.Password);
                _isSetup = false;
            }
            else if (!await _vault.UnlockAsync(MasterPasswordBox.Password))
            {
                LockError.Text = "主密码不正确。";
                if (ShowMasterPasswordBox.IsChecked == true)
                {
                    VisibleMasterPasswordBox.SelectAll();
                }
                else
                {
                    MasterPasswordBox.SelectAll();
                }
                FocusMasterPassword();
                return;
            }

            MasterPasswordBox.Clear();
            ConfirmPasswordBox.Clear();
            VisibleMasterPasswordBox.Clear();
            VisibleConfirmPasswordBox.Clear();
            ShowUnlocked();
        }
        catch (Exception exception)
        {
            LockError.Text = exception.Message;
        }
        finally
        {
            UnlockButton.IsEnabled = true;
        }
    }

    private void ShowUnlocked()
    {
        LockOverlay.Visibility = Visibility.Collapsed;
        VaultContent.IsEnabled = true;
        _lastActivity = DateTimeOffset.UtcNow;
        _viewModel.Refresh();
        SearchBox.Focus();
    }

    private void ConfigureLockScreen()
    {
        LockTitle.Text = _isSetup ? "创建本机保险库" : "解锁保险库";
        LockSubtitle.Text = _isSetup ? "设置至少 12 个字符的主密码" : "输入主密码";
        UnlockButton.Content = _isSetup ? "创建保险库" : "解锁";
        ConfirmPasswordBox.Visibility = _isSetup ? Visibility.Visible : Visibility.Collapsed;
        VisibleConfirmPasswordBox.Visibility = _isSetup && ShowMasterPasswordBox.IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;
        LockedRestoreButton.Visibility = Visibility.Visible;
        WindowsHelloUnlockButton.Visibility = !_isSetup && _windowsHello.IsConfigured
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private async Task RefreshWindowsHelloButtonAsync()
    {
        WindowsHelloUnlockButton.Visibility = !_isSetup && _windowsHello.IsConfigured
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (WindowsHelloUnlockButton.Visibility == Visibility.Visible)
        {
            WindowsHelloUnlockButton.IsEnabled = await _windowsHello.IsAvailableAsync();
            WindowsHelloUnlockButton.ToolTip = WindowsHelloUnlockButton.IsEnabled
                ? "调用 Windows 系统验证，不会读取 PIN"
                : "请先在 Windows 设置中配置 PIN 或 Windows Hello";
        }
    }

    private async void OnAddClick(object sender, RoutedEventArgs eventArgs)
    {
        var editor = new RecordEditorWindow { Owner = this };
        if (editor.ShowDialog() == true && editor.Result is not null)
        {
            await SaveDraftAsync(editor.Result);
        }
    }

    private async void OnEditClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.Tag is not CredentialListItemViewModel item)
        {
            return;
        }
        var record = item.Record;

        try
        {
            var secret = await _vault.GetSecretAsync(record.Id);
            var editor = new RecordEditorWindow(new CredentialDraft(record.Metadata, secret), true) { Owner = this };
            if (editor.ShowDialog() == true && editor.Result is not null)
            {
                await SaveDraftAsync(editor.Result, record.Id);
            }
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private void OnCategoryClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.Tag is CredentialKind kind)
        {
            _viewModel.SelectKind(kind);
        }
    }

    private async void OnOpenWebsiteClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.Tag is not CredentialListItemViewModel item ||
            !item.IsWebsite ||
            !WebsiteLink.TryNormalize(item.Record.Metadata.Target, out var website))
        {
            ShowError("这条网站地址无效，无法在浏览器中打开。");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(website.AbsoluteUri) { UseShellExecute = true });
            await _vault.MarkUsedAsync(item.Record.Id);
            SetStatus("已在默认浏览器中打开网站。 ");
        }
        catch (Exception exception)
        {
            ShowError($"无法打开网站：{exception.Message}");
        }
    }

    private async void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.Tag is not CredentialListItemViewModel item)
        {
            return;
        }
        var record = item.Record;

        if (MessageBox.Show(this, $"确定删除“{record.Metadata.ServiceName}”吗？此操作无法撤销。", "删除凭据", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        await _vault.DeleteAsync(record.Id);
        _viewModel.Refresh();
        SetStatus("凭据已删除。 ");
    }

    private async void OnCopyUsernameClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.Tag is CredentialListItemViewModel item && item.Record.Metadata.Username.Length > 0)
        {
            var record = item.Record;
            _ = _clipboard.CopyAsync(record.Metadata.Username);
            await _vault.MarkUsedAsync(record.Id);
            SetStatus("账号已复制，30 秒后自动清除。 ");
        }
    }

    private async void OnCopyPasswordClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.Tag is not CredentialListItemViewModel item)
        {
            return;
        }
        var record = item.Record;

        try
        {
            var secret = await _vault.GetSecretAsync(record.Id);
            if (secret.Password.Length == 0)
            {
                SetStatus("这条凭据没有保存密码。 ");
                return;
            }
            _ = _clipboard.CopyAsync(secret.Password);
            await _vault.MarkUsedAsync(record.Id);
            SetStatus("密码已复制，30 秒后自动清除。 ");
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async void OnRevealPasswordClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.Tag is not CredentialListItemViewModel item)
        {
            return;
        }

        if (item.IsPasswordVisible)
        {
            item.HidePassword();
            return;
        }

        try
        {
            var secret = await _vault.GetSecretAsync(item.Record.Id);
            item.ShowPassword(secret.Password);
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private void OnPreviousPageClick(object sender, RoutedEventArgs eventArgs) => _viewModel.PreviousPage();

    private void OnNextPageClick(object sender, RoutedEventArgs eventArgs) => _viewModel.NextPage();

    private async Task SaveDraftAsync(CredentialDraft draft, Guid? id = null)
    {
        var duplicate = _search.FindDuplicate(_vault.Records, draft, id);
        if (duplicate is not null)
        {
            var choice = MessageBox.Show(
                this,
                $"已存在“{duplicate.Metadata.ServiceName} / {duplicate.Metadata.Username}”。\n\n选择“是”更新现有记录，选择“否”另存一条。",
                "发现重复凭据",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (choice == MessageBoxResult.Cancel)
            {
                return;
            }
            if (choice == MessageBoxResult.Yes)
            {
                id = duplicate.Id;
            }
        }

        await _vault.SaveAsync(draft, id);
        _viewModel.Refresh();
        SetStatus("凭据已加密保存。 ");
    }

    private async void OnCaptureClick(object sender, RoutedEventArgs eventArgs) => await CaptureAndImportAsync();

    private async Task CaptureAndImportAsync()
    {
        if (_captureInProgress || !_vault.IsUnlocked)
        {
            if (!_vault.IsUnlocked) ShowQuickSearch();
            return;
        }

        _captureInProgress = true;
        try
        {
            var aiSettings = await EnsureAiSettingsAsync();
            if (aiSettings is null) return;
            using var image = await _capture.CaptureRegionAsync(this);
            if (image is not null)
            {
                await ImportImageAsync(image, aiSettings);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
        finally
        {
            _captureInProgress = false;
        }
    }

    private async void OnPasteImageClick(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            var settings = await EnsureAiSettingsAsync();
            if (settings is null) return;
            using var image = _capture.ReadClipboardImage();
            if (image is null)
            {
                ShowError("剪贴板中没有可读取的图片。请复制 PNG/JPEG 图片、截图或图片文件后重试。");
                return;
            }
            await ImportImageAsync(image, settings);
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async void OnDrop(object sender, DragEventArgs eventArgs)
    {
        if (!_vault.IsUnlocked || !eventArgs.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = eventArgs.Data.GetData(DataFormats.FileDrop) as string[];
        var path = files?.FirstOrDefault(ScreenCaptureService.IsSupportedImagePath);
        if (path is null) return;
        try
        {
            using var image = _capture.ReadFile(path);
            var settings = await EnsureAiSettingsAsync();
            if (settings is not null) await ImportImageAsync(image, settings);
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async void OnBrowserImportClick(object sender, RoutedEventArgs eventArgs)
    {
        var fileDialog = new OpenFileDialog
        {
            Title = "选择浏览器导出的密码 CSV",
            Filter = "浏览器密码 CSV (*.csv)|*.csv|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        if (fileDialog.ShowDialog(this) != true) return;

        try
        {
            var parsed = _browserImport.Read(fileDialog.FileName);
            if (parsed.Credentials.Count == 0)
            {
                ShowError("CSV 中没有可导入的凭据。");
                return;
            }

            var preview = new BrowserImportWindow(parsed) { Owner = this };
            if (preview.ShowDialog() != true) return;

            var imported = 0;
            var updated = 0;
            foreach (var draft in preview.SelectedDrafts)
            {
                var duplicate = _search.FindDuplicate(_vault.Records, draft);
                var updateId = preview.UpdateDuplicates ? duplicate?.Id : null;
                await _vault.SaveAsync(draft, updateId);
                if (updateId.HasValue) updated++;
                else imported++;
            }

            _viewModel.Refresh();
            SetStatus($"浏览器导入完成：新增 {imported} 条，更新 {updated} 条。");
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async Task ImportImageAsync(CapturedImage image, AiProviderSettings settings)
    {
        var importer = new AiImportWindow(image, settings, _extractor) { Owner = this };
        if (importer.ShowDialog() == true && importer.Result is not null)
        {
            await SaveDraftAsync(importer.Result);
        }
    }

    private async Task<AiProviderSettings?> EnsureAiSettingsAsync()
    {
        var settings = await _vault.GetAiSettingsAsync();
        if (settings is not null) return settings;
        MessageBox.Show(this, "请先配置支持图片与 JSON 模式的 AI 接口。", "需要 AI 设置", MessageBoxButton.OK, MessageBoxImage.Information);
        OpenSettings();
        return await _vault.GetAiSettingsAsync();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs eventArgs) => OpenSettings();

    private void OpenSettings()
    {
        var settings = new SettingsWindow(_vault, _settingsService, _extractor, _windowsHello) { Owner = this };
        settings.ShowDialog();
        if (settings.ApplicationSettingsChanged)
        {
            _settings = _settingsService.Load();
            AttachHotkeys();
        }
    }

    private async void OnBackupClick(object sender, RoutedEventArgs eventArgs)
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出加密备份",
            Filter = "怪兽密码助手备份 (*.pavault)|*.pavault",
            DefaultExt = ".pavault",
            AddExtension = true,
            FileName = $"PasswordAssistant-{DateTime.Now:yyyyMMdd-HHmm}.pavault"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            await _vault.BackupAsync(dialog.FileName);
            SetStatus("加密备份已导出。 ");
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async void OnRestoreClick(object sender, RoutedEventArgs eventArgs) => await RestoreFromDialogAsync();
    private async void OnLockedRestoreClick(object sender, RoutedEventArgs eventArgs) => await RestoreFromDialogAsync();

    private async Task RestoreFromDialogAsync()
    {
        var fileDialog = new OpenFileDialog { Title = "选择加密备份", Filter = "怪兽密码助手备份 (*.pavault)|*.pavault" };
        if (fileDialog.ShowDialog(this) != true) return;
        var passwordDialog = new PasswordPromptWindow("输入备份的主密码") { Owner = this };
        if (passwordDialog.ShowDialog() != true) return;
        if (await _vault.IsInitializedAsync() && MessageBox.Show(this, "恢复会替换当前保险库，原库会保留为加密的 .rollback 文件。继续吗？", "恢复备份", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        try
        {
            await _vault.RestoreAsync(fileDialog.FileName, passwordDialog.Password);
            _windowsHello.Disable();
            _isSetup = false;
            ShowUnlocked();
            SetStatus("备份已恢复。 ");
        }
        catch (Exception exception)
        {
            LockError.Text = exception.Message;
            ShowError(exception.Message);
        }
    }

    private void OnLockClick(object sender, RoutedEventArgs eventArgs) => LockVault();

    private void OnVaultStateChanged(object? sender, EventArgs eventArgs)
    {
        Dispatcher.Invoke(() =>
        {
            _viewModel.Refresh();
            if (!_vault.IsUnlocked)
            {
                LockOverlay.Visibility = Visibility.Visible;
                VaultContent.IsEnabled = false;
                _isSetup = false;
                ConfigureLockScreen();
                _ = RefreshWindowsHelloButtonAsync();
                MasterPasswordBox.Clear();
                ConfirmPasswordBox.Clear();
                VisibleMasterPasswordBox.Clear();
                VisibleConfirmPasswordBox.Clear();
                ShowMasterPasswordBox.IsChecked = false;
                FocusMasterPassword();
            }
        });
    }

    private void OnIdleTimerTick(object? sender, EventArgs eventArgs)
    {
        if (_vault.IsUnlocked &&
            _settings.AutoLockMinutes > 0 &&
            DateTimeOffset.UtcNow - _lastActivity >= TimeSpan.FromMinutes(_settings.AutoLockMinutes))
        {
            LockVault();
        }
    }

    private void OnPreProcessInput(object sender, PreProcessInputEventArgs eventArgs)
    {
        if (_vault.IsUnlocked && eventArgs.StagingItem.Input is InputEventArgs)
        {
            _lastActivity = DateTimeOffset.UtcNow;
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs eventArgs)
    {
        if (eventArgs.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
        {
            LockVault();
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs eventArgs)
    {
        if (eventArgs.Mode == PowerModes.Suspend) LockVault();
    }

    private void ShowQuickSearch()
    {
        ShowAndActivate();
        if (_vault.IsUnlocked)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
        else
        {
            FocusMasterPassword();
        }
    }

    private void AttachHotkeys()
    {
        try
        {
            _hotkeys.Attach(this, _settings);
        }
        catch (InvalidOperationException exception)
        {
            _viewModel.StatusText = exception.Message;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (_vault.IsUnlocked && eventArgs.Key == Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Clipboard.ContainsImage())
        {
            eventArgs.Handled = true;
            OnPasteImageClick(sender, eventArgs);
        }
    }

    private void SetStatus(string message)
    {
        _viewModel.StatusText = message;
        _viewModel.Refresh();
    }

    private void OnShowMasterPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        var show = ShowMasterPasswordBox.IsChecked == true;
        MasterPasswordBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        VisibleMasterPasswordBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ConfirmPasswordBox.Visibility = !show && _isSetup ? Visibility.Visible : Visibility.Collapsed;
        VisibleConfirmPasswordBox.Visibility = show && _isSetup ? Visibility.Visible : Visibility.Collapsed;
        FocusMasterPassword();
    }

    private void OnMasterPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingMasterPassword) return;
        _syncingMasterPassword = true;
        VisibleMasterPasswordBox.Text = MasterPasswordBox.Password;
        _syncingMasterPassword = false;
    }

    private void OnVisibleMasterPasswordChanged(object sender, System.Windows.Controls.TextChangedEventArgs eventArgs)
    {
        if (_syncingMasterPassword) return;
        _syncingMasterPassword = true;
        MasterPasswordBox.Password = VisibleMasterPasswordBox.Text;
        _syncingMasterPassword = false;
    }

    private void OnConfirmPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingMasterPassword) return;
        _syncingMasterPassword = true;
        VisibleConfirmPasswordBox.Text = ConfirmPasswordBox.Password;
        _syncingMasterPassword = false;
    }

    private void OnVisibleConfirmPasswordChanged(object sender, System.Windows.Controls.TextChangedEventArgs eventArgs)
    {
        if (_syncingMasterPassword) return;
        _syncingMasterPassword = true;
        ConfirmPasswordBox.Password = VisibleConfirmPasswordBox.Text;
        _syncingMasterPassword = false;
    }

    private void FocusMasterPassword()
    {
        if (ShowMasterPasswordBox.IsChecked == true)
        {
            VisibleMasterPasswordBox.Focus();
            VisibleMasterPasswordBox.CaretIndex = VisibleMasterPasswordBox.Text.Length;
        }
        else
        {
            MasterPasswordBox.Focus();
        }
    }

    private void ShowError(string message)
    {
        _viewModel.StatusText = message;
        MessageBox.Show(this, message, "怪兽密码助手", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        if (!_allowClose)
        {
            eventArgs.Cancel = true;
            Hide();
            return;
        }

        _idleTimer.Stop();
        _hotkeys.Dispose();
        InputManager.Current.PreProcessInput -= OnPreProcessInput;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
    }
}
