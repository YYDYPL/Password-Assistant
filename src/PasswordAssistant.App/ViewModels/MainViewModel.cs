using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.App.ViewModels;

public partial class CredentialListItemViewModel(CredentialRecord record) : ObservableObject
{
    [ObservableProperty]
    private bool _isPasswordVisible;

    [ObservableProperty]
    private string _passwordText = "••••••••";

    public CredentialRecord Record { get; } = record;
    public string DisplayName => !string.IsNullOrWhiteSpace(Record.Metadata.ServiceName)
        ? Record.Metadata.ServiceName
        : !string.IsNullOrWhiteSpace(Record.Metadata.Target)
            ? Record.Metadata.Target
            : !string.IsNullOrWhiteSpace(Record.Metadata.Username)
                ? Record.Metadata.Username
                : "未命名凭据";
    public string PasswordIcon => IsPasswordVisible ? "\uED1A" : "\uE7B3";

    partial void OnIsPasswordVisibleChanged(bool value) => OnPropertyChanged(nameof(PasswordIcon));

    public void ShowPassword(string password)
    {
        PasswordText = string.IsNullOrEmpty(password) ? "未保存密码" : password;
        IsPasswordVisible = true;
    }

    public void HidePassword()
    {
        PasswordText = "••••••••";
        IsPasswordVisible = false;
    }
}

public partial class MainViewModel(IVaultService vault, IQuickSearchService search) : ObservableObject
{
    private const int PageSize = 5;
    private int _currentPage = 1;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private CredentialListItemViewModel? _selectedRecord;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private int _totalCount;

    public ObservableCollection<CredentialListItemViewModel> VisibleRecords { get; } = [];
    public bool HasRecords => TotalCount > 0;
    public int CurrentPage => _currentPage;
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public string PageLabel => TotalCount == 0 ? "0 / 0" : $"{CurrentPage} / {TotalPages}";
    public bool CanGoPrevious => CurrentPage > 1;
    public bool CanGoNext => CurrentPage < TotalPages;

    partial void OnSearchTextChanged(string value)
    {
        _currentPage = 1;
        Refresh();
    }

    public void PreviousPage()
    {
        if (!CanGoPrevious) return;
        _currentPage--;
        Refresh();
    }

    public void NextPage()
    {
        if (!CanGoNext) return;
        _currentPage++;
        Refresh();
    }

    public void Refresh()
    {
        var selectedId = SelectedRecord?.Record.Id;
        var matches = vault.IsUnlocked
            ? search.Search(vault.Records, SearchText, int.MaxValue)
            : [];
        TotalCount = matches.Count;
        _currentPage = Math.Clamp(_currentPage, 1, Math.Max(1, TotalPages));

        VisibleRecords.Clear();
        foreach (var record in matches.Skip((_currentPage - 1) * PageSize).Take(PageSize))
        {
            VisibleRecords.Add(new CredentialListItemViewModel(record));
        }

        SelectedRecord = selectedId is null ? null : VisibleRecords.FirstOrDefault(item => item.Record.Id == selectedId);
        OnPropertyChanged(nameof(HasRecords));
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(TotalPages));
        OnPropertyChanged(nameof(PageLabel));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
    }
}
