using System.Windows;
using PasswordAssistant.App.Data;
using PasswordAssistant.App.Security;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.App;

public partial class App : System.Windows.Application
{
    private SingleInstanceManager? _singleInstance;
    private TrayIconService? _tray;
    private VaultService? _vault;
    private SecureClipboardService? _clipboard;
    private WebsiteIconService? _websiteIcons;

    protected override async void OnStartup(StartupEventArgs eventArgs)
    {
        base.OnStartup(eventArgs);
        _singleInstance = new SingleInstanceManager();
        if (!_singleInstance.IsFirstInstance)
        {
            try { await _singleInstance.SignalFirstInstanceAsync(); } catch { }
            Shutdown();
            return;
        }

        var configuredDataDirectory = Environment.GetEnvironmentVariable("PASSWORD_ASSISTANT_DATA_DIR");
        var dataDirectory = string.IsNullOrWhiteSpace(configuredDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PasswordAssistant")
            : Path.GetFullPath(configuredDataDirectory);
        Directory.CreateDirectory(dataDirectory);
        var database = new VaultDatabase(Path.Combine(dataDirectory, "vault.db"));
        _vault = new VaultService(database, new CryptoService());
        _clipboard = new SecureClipboardService(Dispatcher);
        _websiteIcons = new WebsiteIconService();
        var appSettings = new ApplicationSettingsService(Path.Combine(dataDirectory, "app-settings.json"));
        var windowsHello = new WindowsHelloService(Path.Combine(dataDirectory, "windows-hello.dat"));
        var window = new MainWindow(
            _vault,
            new QuickSearchService(),
            new ScreenCaptureService(),
            new AiCredentialExtractor(),
            _clipboard,
            appSettings,
            new GlobalHotkeyService(),
            windowsHello,
            new BrowserCsvImportService(),
            _websiteIcons);
        MainWindow = window;

        _singleInstance.ActivationRequested += (_, _) => Dispatcher.Invoke(window.ShowAndActivate);
        _singleInstance.StartListening();
        _tray = new TrayIconService(window.ShowAndActivate, window.LockVault, ExitApplication);
        window.Show();
    }

    private void ExitApplication()
    {
        if (MainWindow is MainWindow window)
        {
            window.AllowClose();
            window.Close();
        }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs eventArgs)
    {
        _tray?.Dispose();
        _clipboard?.Dispose();
        _websiteIcons?.Dispose();
        _vault?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(eventArgs);
    }
}
