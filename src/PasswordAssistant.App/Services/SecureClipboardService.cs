using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace PasswordAssistant.App.Services;

public interface ISecureClipboardService
{
    Task CopyAsync(string value, TimeSpan? clearAfter = null, CancellationToken cancellationToken = default);
    void ClearOwnedContent();
}

public sealed class SecureClipboardService(Dispatcher dispatcher) : ISecureClipboardService, IDisposable
{
    private CancellationTokenSource? _clearCancellation;
    private byte[]? _ownedHash;

    public async Task CopyAsync(string value, TimeSpan? clearAfter = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);
        await dispatcher.InvokeAsync(() => SetTextWithRetry(value));
        var valueBytes = Encoding.UTF8.GetBytes(value);
        try
        {
            ReplaceOwnedHash(SHA256.HashData(valueBytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(valueBytes);
        }
        _clearCancellation?.Cancel();
        _clearCancellation?.Dispose();
        _clearCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _ = ClearLaterAsync(clearAfter ?? TimeSpan.FromSeconds(30), _clearCancellation.Token);
    }

    private async Task ClearLaterAsync(TimeSpan clearAfter, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(clearAfter, cancellationToken);
            await dispatcher.InvokeAsync(ClearOwnedContent);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void ClearOwnedContent()
    {
        if (_ownedHash is null)
        {
            return;
        }

        try
        {
            if (Clipboard.ContainsText())
            {
                var currentHash = SHA256.HashData(Encoding.UTF8.GetBytes(Clipboard.GetText()));
                try
                {
                    if (CryptographicOperations.FixedTimeEquals(_ownedHash, currentHash))
                    {
                        Clipboard.Clear();
                    }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(currentHash);
                }
            }
        }
        catch (COMException)
        {
        }
        finally
        {
            ReplaceOwnedHash(null);
        }
    }

    public void Dispose()
    {
        _clearCancellation?.Cancel();
        _clearCancellation?.Dispose();
        ClearOwnedContent();
    }

    private static void SetTextWithRetry(string value)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                Clipboard.SetText(value);
                return;
            }
            catch (COMException) when (attempt < 3)
            {
                Thread.Sleep(35);
            }
        }
    }

    private void ReplaceOwnedHash(byte[]? value)
    {
        if (_ownedHash is not null)
        {
            CryptographicOperations.ZeroMemory(_ownedHash);
        }

        _ownedHash = value;
    }
}
