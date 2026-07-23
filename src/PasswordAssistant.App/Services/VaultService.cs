using System.Security.Cryptography;
using System.Text.Json;
using PasswordAssistant.App.Data;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Security;

namespace PasswordAssistant.App.Services;

public sealed class VaultService(VaultDatabase database, CryptoService crypto) : IVaultService, IDisposable
{
    private const int RecordVersion = 1;
    private const string VaultKeyAad = "PasswordAssistant|vault-key|1";
    private const string AiSettingsKey = "ai-provider";
    private readonly Dictionary<Guid, CredentialRecord> _records = [];
    private readonly Dictionary<Guid, EncryptedCredentialRow> _encryptedRows = [];
    private byte[]? _vaultKey;

    public bool IsUnlocked => _vaultKey is not null;
    public IReadOnlyList<CredentialRecord> Records => _records.Values.OrderByDescending(static record => record.UpdatedAt).ToArray();
    public event EventHandler? StateChanged;

    public async Task<bool> IsInitializedAsync(CancellationToken cancellationToken = default)
    {
        await database.InitializeAsync(cancellationToken);
        return await database.HasHeaderAsync(cancellationToken);
    }

    public async Task InitializeAsync(string masterPassword, CancellationToken cancellationToken = default)
    {
        ValidateMasterPassword(masterPassword);
        await database.InitializeAsync(cancellationToken);
        if (await database.HasHeaderAsync(cancellationToken))
        {
            throw new InvalidOperationException("保险库已经初始化。此操作不会覆盖现有数据。");
        }

        var salt = crypto.CreateSalt();
        var wrappingKey = crypto.DeriveKey(masterPassword, salt);
        var vaultKey = crypto.CreateKey();
        try
        {
            var wrapped = crypto.Encrypt(vaultKey, wrappingKey, VaultKeyAad);
            await database.WriteHeaderAsync(
                new VaultHeader(salt, CryptoService.OpsLimit, CryptoService.MemLimit, wrapped.Nonce, wrapped.Ciphertext),
                cancellationToken);
            SetVaultKey(vaultKey);
            await LoadMetadataAsync(cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
            CryptographicOperations.ZeroMemory(vaultKey);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<bool> UnlockAsync(string masterPassword, CancellationToken cancellationToken = default)
    {
        await database.InitializeAsync(cancellationToken);
        var header = await database.ReadHeaderAsync(cancellationToken)
            ?? throw new InvalidOperationException("保险库尚未初始化。");
        var wrappingKey = crypto.DeriveKey(masterPassword, header.Salt, header.OpsLimit, header.MemLimit);
        byte[] vaultKey;
        try
        {
            vaultKey = crypto.Decrypt(
                new EncryptedPayload(header.WrapNonce, header.WrappedKey),
                wrappingKey,
                VaultKeyAad);
        }
        catch (CryptographicException)
        {
            Lock();
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
        }

        try
        {
            SetVaultKey(vaultKey);
            await LoadMetadataAsync(cancellationToken);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (CryptographicException exception)
        {
            Lock();
            throw new InvalidDataException("保险库完整性校验失败，数据可能已损坏或被修改。", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }
    }

    public void Lock()
    {
        if (_vaultKey is not null)
        {
            CryptographicOperations.ZeroMemory(_vaultKey);
            _vaultKey = null;
        }

        _records.Clear();
        _encryptedRows.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<bool> VerifyMasterPasswordAsync(string masterPassword, CancellationToken cancellationToken = default)
    {
        var currentKey = RequireKey();
        var header = await database.ReadHeaderAsync(cancellationToken)
            ?? throw new InvalidOperationException("保险库尚未初始化。");
        var wrappingKey = crypto.DeriveKey(masterPassword, header.Salt, header.OpsLimit, header.MemLimit);
        byte[]? candidateKey = null;
        try
        {
            candidateKey = crypto.Decrypt(
                new EncryptedPayload(header.WrapNonce, header.WrappedKey),
                wrappingKey,
                VaultKeyAad);
            return CryptographicOperations.FixedTimeEquals(currentKey, candidateKey);
        }
        catch (CryptographicException)
        {
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
            if (candidateKey is not null) CryptographicOperations.ZeroMemory(candidateKey);
        }
    }

    public async Task<CredentialRecord> SaveAsync(CredentialDraft draft, Guid? id = null, CancellationToken cancellationToken = default)
    {
        var key = RequireKey();
        ValidateDraft(draft);

        var recordId = id ?? Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var existing = id.HasValue && _records.TryGetValue(recordId, out var found) ? found : null;
        var metadataBytes = JsonSerializer.SerializeToUtf8Bytes(draft.Metadata);
        var secretBytes = JsonSerializer.SerializeToUtf8Bytes(draft.Secret);
        try
        {
            var metadataPayload = crypto.Encrypt(metadataBytes, key, RecordAad(recordId, "metadata", RecordVersion));
            var secretPayload = crypto.Encrypt(secretBytes, key, RecordAad(recordId, "secret", RecordVersion));
            var row = new EncryptedCredentialRow(
                recordId,
                RecordVersion,
                metadataPayload.Nonce,
                metadataPayload.Ciphertext,
                secretPayload.Nonce,
                secretPayload.Ciphertext,
                existing?.CreatedAt ?? now,
                now,
                existing?.LastUsedAt);
            await database.UpsertCredentialAsync(row, cancellationToken);
            var record = new CredentialRecord(recordId, RecordVersion, draft.Metadata, row.CreatedAt, now, row.LastUsedAt);
            _records[recordId] = record;
            _encryptedRows[recordId] = row;
            StateChanged?.Invoke(this, EventArgs.Empty);
            return record;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(metadataBytes);
            CryptographicOperations.ZeroMemory(secretBytes);
        }
    }

    public Task<CredentialSecret> GetSecretAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = RequireKey();
        if (!_encryptedRows.TryGetValue(id, out var row))
        {
            throw new KeyNotFoundException("找不到指定凭据。");
        }

        var plaintext = crypto.Decrypt(
            new EncryptedPayload(row.SecretNonce, row.SecretCiphertext),
            key,
            RecordAad(row.Id, "secret", row.Version));
        try
        {
            return Task.FromResult(JsonSerializer.Deserialize<CredentialSecret>(plaintext)
                ?? throw new InvalidDataException("凭据内容无效。"));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RequireKey();
        await database.DeleteCredentialAsync(id, cancellationToken);
        _records.Remove(id);
        _encryptedRows.Remove(id);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task MarkUsedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RequireKey();
        if (!_records.TryGetValue(id, out var record) || !_encryptedRows.TryGetValue(id, out var row))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        await database.UpdateLastUsedAsync(id, now, cancellationToken);
        _records[id] = record with { LastUsedAt = now };
        _encryptedRows[id] = row with { LastUsedAt = now };
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ChangeMasterPasswordAsync(string oldPassword, string newPassword, CancellationToken cancellationToken = default)
    {
        var key = RequireKey();
        ValidateMasterPassword(newPassword);
        var header = await database.ReadHeaderAsync(cancellationToken)
            ?? throw new InvalidOperationException("保险库尚未初始化。");
        var oldWrappingKey = crypto.DeriveKey(oldPassword, header.Salt, header.OpsLimit, header.MemLimit);
        var newSalt = crypto.CreateSalt();
        var newWrappingKey = crypto.DeriveKey(newPassword, newSalt);
        byte[]? validationKey = null;
        try
        {
            validationKey = crypto.Decrypt(new EncryptedPayload(header.WrapNonce, header.WrappedKey), oldWrappingKey, VaultKeyAad);
            if (!CryptographicOperations.FixedTimeEquals(key, validationKey))
            {
                throw new UnauthorizedAccessException("当前主密码不正确。");
            }

            var wrapped = crypto.Encrypt(key, newWrappingKey, VaultKeyAad);
            await database.WriteHeaderAsync(
                new VaultHeader(newSalt, CryptoService.OpsLimit, CryptoService.MemLimit, wrapped.Nonce, wrapped.Ciphertext),
                cancellationToken);
        }
        catch (CryptographicException exception)
        {
            throw new UnauthorizedAccessException("当前主密码不正确。", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(oldWrappingKey);
            CryptographicOperations.ZeroMemory(newWrappingKey);
            if (validationKey is not null)
            {
                CryptographicOperations.ZeroMemory(validationKey);
            }
        }
    }

    public async Task<AiProviderSettings?> GetAiSettingsAsync(CancellationToken cancellationToken = default)
    {
        var key = RequireKey();
        var row = await database.ReadSettingAsync(AiSettingsKey, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var plaintext = crypto.Decrypt(
            new EncryptedPayload(row.Nonce, row.Ciphertext),
            key,
            SettingAad(row.Key, row.Version));
        try
        {
            return JsonSerializer.Deserialize<AiProviderSettings>(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public async Task SaveAiSettingsAsync(AiProviderSettings settings, CancellationToken cancellationToken = default)
    {
        var key = RequireKey();
        ValidateAiSettings(settings);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(settings);
        try
        {
            var payload = crypto.Encrypt(plaintext, key, SettingAad(AiSettingsKey, 1));
            await database.UpsertSettingAsync(new EncryptedSettingRow(AiSettingsKey, 1, payload.Nonce, payload.Ciphertext), cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public async Task BackupAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        RequireKey();
        if (!string.Equals(Path.GetExtension(destinationPath), ".pavault", StringComparison.OrdinalIgnoreCase))
        {
            destinationPath += ".pavault";
        }

        if (string.Equals(Path.GetFullPath(destinationPath), database.DatabasePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("备份文件不能覆盖当前保险库。 ");
        }

        await database.BackupToAsync(destinationPath, cancellationToken);
    }

    public async Task RestoreAsync(string sourcePath, string backupPassword, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("找不到备份文件。", sourcePath);
        }

        var sourceDatabase = new VaultDatabase(sourcePath);
        await ValidateBackupAsync(sourceDatabase, backupPassword, cancellationToken);
        Lock();
        await database.ReplaceFromAsync(sourcePath, cancellationToken);
        await database.InitializeAsync(cancellationToken);
        if (!await UnlockAsync(backupPassword, cancellationToken))
        {
            throw new InvalidDataException("备份替换后无法解锁。原保险库保存在 .rollback 文件中。");
        }
    }

    private async Task ValidateBackupAsync(VaultDatabase sourceDatabase, string password, CancellationToken cancellationToken)
    {
        VaultHeader header;
        try
        {
            header = await sourceDatabase.ReadHeaderAsync(cancellationToken)
                ?? throw new InvalidDataException("备份不包含保险库头。 ");
        }
        catch (Microsoft.Data.Sqlite.SqliteException exception)
        {
            throw new InvalidDataException("所选文件不是有效的怪兽密码助手备份。", exception);
        }

        var wrappingKey = crypto.DeriveKey(password, header.Salt, header.OpsLimit, header.MemLimit);
        byte[]? backupKey = null;
        try
        {
            try
            {
                backupKey = crypto.Decrypt(new EncryptedPayload(header.WrapNonce, header.WrappedKey), wrappingKey, VaultKeyAad);
            }
            catch (CryptographicException exception)
            {
                throw new UnauthorizedAccessException("备份主密码不正确。", exception);
            }

            foreach (var row in await sourceDatabase.ReadCredentialsAsync(cancellationToken))
            {
                var metadata = crypto.Decrypt(new EncryptedPayload(row.MetadataNonce, row.MetadataCiphertext), backupKey, RecordAad(row.Id, "metadata", row.Version));
                var secret = crypto.Decrypt(new EncryptedPayload(row.SecretNonce, row.SecretCiphertext), backupKey, RecordAad(row.Id, "secret", row.Version));
                CryptographicOperations.ZeroMemory(metadata);
                CryptographicOperations.ZeroMemory(secret);
            }
        }
        catch (CryptographicException exception)
        {
            throw new InvalidDataException("备份完整性校验失败。", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
            if (backupKey is not null) CryptographicOperations.ZeroMemory(backupKey);
        }
    }

    public void Dispose() => Lock();

    private async Task LoadMetadataAsync(CancellationToken cancellationToken)
    {
        var key = RequireKey();
        _records.Clear();
        _encryptedRows.Clear();
        foreach (var row in await database.ReadCredentialsAsync(cancellationToken))
        {
            var plaintext = crypto.Decrypt(
                new EncryptedPayload(row.MetadataNonce, row.MetadataCiphertext),
                key,
                RecordAad(row.Id, "metadata", row.Version));
            try
            {
                var metadata = JsonSerializer.Deserialize<CredentialMetadata>(plaintext)
                    ?? throw new InvalidDataException($"凭据 {row.Id} 的元数据无效。");
                _records[row.Id] = new CredentialRecord(row.Id, row.Version, metadata, row.CreatedAt, row.UpdatedAt, row.LastUsedAt);
                _encryptedRows[row.Id] = row;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
    }

    private void SetVaultKey(byte[] value)
    {
        Lock();
        _vaultKey = value.ToArray();
    }

    private byte[] RequireKey() => _vaultKey ?? throw new InvalidOperationException("保险库已锁定。");

    private static string RecordAad(Guid id, string blobType, int version) => $"{id:D}|{blobType}|{version}";
    private static string SettingAad(string key, int version) => $"setting|{key}|{version}";

    private static void ValidateMasterPassword(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.EnumerateRunes().Count() < 12)
        {
            throw new ArgumentException("主密码至少需要 12 个字符。", nameof(password));
        }
    }

    private static void ValidateDraft(CredentialDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.IsEmpty)
        {
            throw new ArgumentException("至少填写一项内容。", nameof(draft));
        }
    }

    private static void ValidateAiSettings(AiProviderSettings settings)
    {
        ValidateAiProvider(settings.Primary, "主");
        if (settings.Backup is not null) ValidateAiProvider(settings.Backup, "备用");

        if (settings.TimeoutSeconds is < 10 or > 180)
        {
            throw new ArgumentException("超时时间必须在 10 到 180 秒之间。", nameof(settings));
        }
    }

    private static void ValidateAiProvider(AiProviderConfiguration provider, string label)
    {
        if (!Uri.TryCreate(provider.Endpoint, UriKind.Absolute, out var endpoint))
        {
            throw new ArgumentException($"{label} AI 接口地址无效。", nameof(provider));
        }

        if (!endpoint.IsLoopback && endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException($"{label} AI 的非本机接口必须使用 HTTPS。", nameof(provider));
        }

        if (string.IsNullOrWhiteSpace(provider.Model) || string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            throw new ArgumentException($"{label} AI 的模型和 API Key 不能为空。", nameof(provider));
        }
    }
}
