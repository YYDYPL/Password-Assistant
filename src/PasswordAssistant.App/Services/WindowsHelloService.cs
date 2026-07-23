using System.Security.Cryptography;
using System.Text;
using Windows.Security.Credentials.UI;

namespace PasswordAssistant.App.Services;

public enum WindowsHelloCredentialStatus
{
    Verified,
    NotConfigured,
    Unavailable,
    Canceled,
    Failed
}

public sealed record WindowsHelloCredentialResult(
    WindowsHelloCredentialStatus Status,
    string? MasterPassword = null,
    string Message = "");

public interface IWindowsHelloService
{
    bool IsConfigured { get; }
    Task<bool> IsAvailableAsync();
    Task EnableAsync(string masterPassword);
    void Disable();
    Task<WindowsHelloCredentialResult> RequestCredentialAsync();
}

public sealed class WindowsHelloService(string credentialPath) : IWindowsHelloService
{
    private static readonly byte[] Entropy = SHA256.HashData(Encoding.UTF8.GetBytes("PasswordAssistant|WindowsHello|v1"));
    private readonly string _credentialPath = Path.GetFullPath(credentialPath);

    public bool IsConfigured => File.Exists(_credentialPath);

    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            return await UserConsentVerifier.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available;
        }
        catch
        {
            return false;
        }
    }

    public async Task EnableAsync(string masterPassword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(masterPassword);
        var verification = await UserConsentVerifier.RequestVerificationAsync("启用怪兽密码助手的 Windows Hello / PIN 解锁");
        if (verification != UserConsentVerificationResult.Verified)
        {
            throw new InvalidOperationException(ToMessage(verification));
        }

        var plaintext = Encoding.UTF8.GetBytes(masterPassword);
        byte[]? protectedData = null;
        try
        {
            protectedData = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(_credentialPath)!);
            var temporaryPath = _credentialPath + ".tmp";
            await File.WriteAllBytesAsync(temporaryPath, protectedData);
            File.Move(temporaryPath, _credentialPath, true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (protectedData is not null) CryptographicOperations.ZeroMemory(protectedData);
        }
    }

    public void Disable()
    {
        try
        {
            if (File.Exists(_credentialPath)) File.Delete(_credentialPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public async Task<WindowsHelloCredentialResult> RequestCredentialAsync()
    {
        if (!IsConfigured)
        {
            return new(WindowsHelloCredentialStatus.NotConfigured, Message: "请先在设置中启用 Windows Hello / PIN 解锁。");
        }

        if (!await IsAvailableAsync())
        {
            return new(WindowsHelloCredentialStatus.Unavailable, Message: "此电脑尚未配置可用的 Windows Hello 或 PIN。");
        }

        var verification = await UserConsentVerifier.RequestVerificationAsync("解锁怪兽密码助手");
        if (verification != UserConsentVerificationResult.Verified)
        {
            var status = verification == UserConsentVerificationResult.Canceled
                ? WindowsHelloCredentialStatus.Canceled
                : WindowsHelloCredentialStatus.Failed;
            return new(status, Message: ToMessage(verification));
        }

        byte[]? protectedData = null;
        byte[]? plaintext = null;
        try
        {
            protectedData = await File.ReadAllBytesAsync(_credentialPath);
            plaintext = ProtectedData.Unprotect(protectedData, Entropy, DataProtectionScope.CurrentUser);
            return new(WindowsHelloCredentialStatus.Verified, Encoding.UTF8.GetString(plaintext));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return new(WindowsHelloCredentialStatus.Failed, Message: "Windows Hello 解锁数据已失效，请使用主密码解锁后重新启用。");
        }
        finally
        {
            if (protectedData is not null) CryptographicOperations.ZeroMemory(protectedData);
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static string ToMessage(UserConsentVerificationResult result) => result switch
    {
        UserConsentVerificationResult.Canceled => "已取消 Windows Hello 验证。",
        UserConsentVerificationResult.DeviceNotPresent => "没有可用的 Windows Hello 验证设备。",
        UserConsentVerificationResult.NotConfiguredForUser => "请先在 Windows 设置中配置 PIN 或 Windows Hello。",
        UserConsentVerificationResult.DisabledByPolicy => "Windows Hello 已被系统策略禁用。",
        UserConsentVerificationResult.RetriesExhausted => "Windows Hello 验证失败次数过多，请稍后重试。",
        _ => "Windows Hello 验证失败。"
    };
}
