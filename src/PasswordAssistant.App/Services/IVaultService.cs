using PasswordAssistant.App.Models;

namespace PasswordAssistant.App.Services;

public interface IVaultService
{
    bool IsUnlocked { get; }
    IReadOnlyList<CredentialRecord> Records { get; }
    event EventHandler? StateChanged;
    Task<bool> IsInitializedAsync(CancellationToken cancellationToken = default);
    Task InitializeAsync(string masterPassword, CancellationToken cancellationToken = default);
    Task<bool> UnlockAsync(string masterPassword, CancellationToken cancellationToken = default);
    Task<bool> VerifyMasterPasswordAsync(string masterPassword, CancellationToken cancellationToken = default);
    void Lock();
    Task<CredentialRecord> SaveAsync(CredentialDraft draft, Guid? id = null, CancellationToken cancellationToken = default);
    Task<CredentialSecret> GetSecretAsync(Guid id, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task MarkUsedAsync(Guid id, CancellationToken cancellationToken = default);
    Task ChangeMasterPasswordAsync(string oldPassword, string newPassword, CancellationToken cancellationToken = default);
    Task<AiProviderSettings?> GetAiSettingsAsync(CancellationToken cancellationToken = default);
    Task SaveAiSettingsAsync(AiProviderSettings settings, CancellationToken cancellationToken = default);
    Task BackupAsync(string destinationPath, CancellationToken cancellationToken = default);
    Task RestoreAsync(string sourcePath, string backupPassword, CancellationToken cancellationToken = default);
}
