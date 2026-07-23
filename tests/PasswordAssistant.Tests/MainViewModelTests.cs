using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;
using PasswordAssistant.App.ViewModels;

namespace PasswordAssistant.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void SelectKind_FiltersTheCurrentViewAndResetsPagination()
    {
        var records = Enumerable.Range(1, 6)
            .Select(index => Record($"网站 {index}", CredentialKind.Website))
            .Append(Record("桌面应用", CredentialKind.Application))
            .Append(Record("恢复码", CredentialKind.Other))
            .ToArray();
        var viewModel = new MainViewModel(new TestVaultService(records), new QuickSearchService());

        viewModel.Refresh();
        viewModel.NextPage();
        viewModel.SelectKind(CredentialKind.Application);

        var item = Assert.Single(viewModel.VisibleRecords);
        Assert.Equal("桌面应用", item.Record.Metadata.ServiceName);
        Assert.Equal(1, viewModel.TotalCount);
        Assert.Equal(1, viewModel.CurrentPage);
        Assert.Equal("1 / 1", viewModel.PageLabel);
    }

    private static CredentialRecord Record(string name, CredentialKind kind) => new(
        Guid.NewGuid(),
        1,
        new CredentialMetadata(name, kind, kind == CredentialKind.Website ? "example.com" : name, "user", []),
        DateTimeOffset.UtcNow,
        DateTimeOffset.UtcNow,
        null);

    private sealed class TestVaultService(IReadOnlyList<CredentialRecord> records) : IVaultService
    {
        public bool IsUnlocked => true;
        public IReadOnlyList<CredentialRecord> Records => records;
        public event EventHandler? StateChanged { add { } remove { } }
        public Task<bool> IsInitializedAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task InitializeAsync(string masterPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> UnlockAsync(string masterPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> VerifyMasterPasswordAsync(string masterPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Lock() => throw new NotSupportedException();
        public Task<CredentialRecord> SaveAsync(CredentialDraft draft, Guid? id = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CredentialSecret> GetSecretAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task MarkUsedAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task ChangeMasterPasswordAsync(string oldPassword, string newPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<AiProviderSettings?> GetAiSettingsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SaveAiSettingsAsync(AiProviderSettings settings, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task BackupAsync(string destinationPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RestoreAsync(string sourcePath, string backupPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
