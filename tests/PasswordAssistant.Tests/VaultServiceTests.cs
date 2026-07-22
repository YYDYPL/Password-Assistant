using System.Text;
using Microsoft.Data.Sqlite;
using PasswordAssistant.App.Data;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Security;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.Tests;

public sealed class VaultServiceTests : IDisposable
{
    private const string MasterPassword = "Correct-Horse-9274";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "PasswordAssistant.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Vault_SavesOnlyCiphertextAndUnlocksWithCorrectPassword()
    {
        var (vault, path) = CreateVault();
        await vault.InitializeAsync(MasterPassword);
        var saved = await vault.SaveAsync(Draft("Example Secret Site", "private-user", "Very-Secret-Password"));
        vault.Lock();

        Assert.False(await vault.UnlockAsync("Wrong-Password-000"));
        Assert.True(await vault.UnlockAsync(MasterPassword));
        Assert.Equal("Example Secret Site", Assert.Single(vault.Records).Metadata.ServiceName);
        Assert.Equal("Very-Secret-Password", (await vault.GetSecretAsync(saved.Id)).Password);

        foreach (var file in Directory.EnumerateFiles(_directory, "vault.db*"))
        {
            var bytes = await File.ReadAllBytesAsync(file);
            Assert.DoesNotContain(Encoding.UTF8.GetBytes("Example Secret Site"), bytes);
            Assert.DoesNotContain(Encoding.UTF8.GetBytes("Very-Secret-Password"), bytes);
        }
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task ChangeMasterPassword_InvalidatesOldPasswordWithoutReencryptingRecords()
    {
        var (vault, _) = CreateVault();
        await vault.InitializeAsync(MasterPassword);
        var saved = await vault.SaveAsync(Draft("Service", "user", "secret"));

        await vault.ChangeMasterPasswordAsync(MasterPassword, "A-New-Master-Password-88");
        vault.Lock();

        Assert.False(await vault.UnlockAsync(MasterPassword));
        Assert.True(await vault.UnlockAsync("A-New-Master-Password-88"));
        Assert.Equal("secret", (await vault.GetSecretAsync(saved.Id)).Password);
    }

    [Fact]
    public async Task VerifyMasterPassword_ChecksPasswordWithoutChangingUnlockState()
    {
        var (vault, _) = CreateVault();
        await vault.InitializeAsync(MasterPassword);

        Assert.True(await vault.VerifyMasterPasswordAsync(MasterPassword));
        Assert.False(await vault.VerifyMasterPasswordAsync("Wrong-Password-000"));
        Assert.True(vault.IsUnlocked);
    }

    [Fact]
    public async Task Unlock_RejectsTamperedRecordAsIntegrityFailure()
    {
        var (vault, path) = CreateVault();
        await vault.InitializeAsync(MasterPassword);
        await vault.SaveAsync(Draft("Tamper Target", "user", "secret"));
        vault.Lock();

        await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE credentials SET metadata_ciphertext = zeroblob(length(metadata_ciphertext));";
            await command.ExecuteNonQueryAsync();
        }

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => vault.UnlockAsync(MasterPassword));
        Assert.Contains("完整性", exception.Message);
    }

    [Fact]
    public async Task BackupAndRestore_RestoresConsistentEncryptedSnapshot()
    {
        var (vault, _) = CreateVault();
        await vault.InitializeAsync(MasterPassword);
        var first = await vault.SaveAsync(Draft("First", "one", "secret-one"));
        var backupPath = Path.Combine(_directory, "snapshot.pavault");
        await vault.BackupAsync(backupPath);
        await vault.SaveAsync(Draft("Second", "two", "secret-two"));

        await vault.RestoreAsync(backupPath, MasterPassword);

        var restored = Assert.Single(vault.Records);
        Assert.Equal(first.Id, restored.Id);
        Assert.Equal("secret-one", (await vault.GetSecretAsync(first.Id)).Password);
        var rollbackPath = Path.Combine(_directory, "vault.db.rollback");
        Assert.True(File.Exists(rollbackPath));
        var rollback = new VaultService(new VaultDatabase(rollbackPath), new CryptoService());
        Assert.True(await rollback.UnlockAsync(MasterPassword));
        Assert.Equal(2, rollback.Records.Count);
    }

    [Fact]
    public async Task Restore_RejectsWrongBackupPasswordWithoutReplacingCurrentVault()
    {
        var (vault, _) = CreateVault();
        await vault.InitializeAsync(MasterPassword);
        await vault.SaveAsync(Draft("Current", "user", "secret"));
        var backupPath = Path.Combine(_directory, "snapshot.pavault");
        await vault.BackupAsync(backupPath);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RestoreAsync(backupPath, "Wrong-Password-000"));
        Assert.True(vault.IsUnlocked);
        Assert.Equal("Current", Assert.Single(vault.Records).Metadata.ServiceName);
    }

    [Fact]
    public async Task Save_AllowsPartialCredentialButRejectsCompletelyEmptyRecord()
    {
        var (vault, _) = CreateVault();
        await vault.InitializeAsync(MasterPassword);
        var partial = new CredentialDraft(
            new CredentialMetadata(string.Empty, CredentialKind.Other, string.Empty, "only-a-username", []),
            new CredentialSecret(string.Empty, string.Empty));

        var saved = await vault.SaveAsync(partial);

        Assert.Equal("only-a-username", saved.Metadata.Username);
        var empty = new CredentialDraft(
            new CredentialMetadata(string.Empty, CredentialKind.Other, string.Empty, string.Empty, []),
            new CredentialSecret(string.Empty, string.Empty));
        await Assert.ThrowsAsync<ArgumentException>(() => vault.SaveAsync(empty));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); } catch { }
    }

    private (VaultService Vault, string Path) CreateVault()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "vault.db");
        return (new VaultService(new VaultDatabase(path), new CryptoService()), path);
    }

    private static CredentialDraft Draft(string name, string username, string password) => new(
        new CredentialMetadata(name, CredentialKind.Website, $"https://{name.Replace(' ', '-').ToLowerInvariant()}.invalid", username, ["test"]),
        new CredentialSecret(password, "private notes"));
}
