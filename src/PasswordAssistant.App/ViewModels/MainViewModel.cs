using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.App.ViewModels;

public partial class CredentialListItemViewModel(CredentialRecord record, IWebsiteIconService? websiteIcons = null) : ObservableObject
{
    [ObservableProperty]
    private bool _isPasswordVisible;

    [ObservableProperty]
    private string _passwordText = "••••••••";

    [ObservableProperty]
    private BitmapSource? _websiteIcon;

    public CredentialRecord Record { get; } = record;
    public bool IsWebsite => Record.Metadata.Kind == CredentialKind.Website;
    public bool HasWebsiteIcon => WebsiteIcon is not null;
    public bool HasUsername => !string.IsNullOrWhiteSpace(Record.Metadata.Username);
    public bool HasTarget => !string.IsNullOrWhiteSpace(Record.Metadata.Target);
    public bool ShowMetadataSeparator => HasUsername && HasTarget;
    public bool CanOpenWebsite => IsWebsite && WebsiteLink.TryNormalize(Record.Metadata.Target, out _);
    public bool ShowPlainTarget => HasTarget && !CanOpenWebsite;
    public string KindGlyph => Record.Metadata.Kind switch
    {
        CredentialKind.Website => "\uE774",
        CredentialKind.Application => "\uE950",
        _ => "\uE72E"
    };
    public string IconBackground => Record.Metadata.Kind switch
    {
        CredentialKind.Website => "#E6F0FF",
        CredentialKind.Application => "#E6F7EF",
        _ => "#FFF2E7"
    };
    public string IconForeground => Record.Metadata.Kind switch
    {
        CredentialKind.Website => "#246BFD",
        CredentialKind.Application => "#147D64",
        _ => "#B65A16"
    };
    public string DisplayName => !string.IsNullOrWhiteSpace(Record.Metadata.ServiceName)
        ? Record.Metadata.ServiceName
        : !string.IsNullOrWhiteSpace(Record.Metadata.Target)
            ? Record.Metadata.Target
            : !string.IsNullOrWhiteSpace(Record.Metadata.Username)
                ? Record.Metadata.Username
                : "未命名凭据";
    public string PasswordIcon => IsPasswordVisible ? "\uED1A" : "\uE7B3";

    partial void OnIsPasswordVisibleChanged(bool value) => OnPropertyChanged(nameof(PasswordIcon));
    partial void OnWebsiteIconChanged(BitmapSource? value) => OnPropertyChanged(nameof(HasWebsiteIcon));

    public async Task LoadWebsiteIconAsync()
    {
        if (!IsWebsite || websiteIcons is null || string.IsNullOrWhiteSpace(Record.Metadata.Target))
        {
            return;
        }

        try
        {
            WebsiteIcon = await websiteIcons.GetIconAsync(Record.Metadata.Target);
        }
        catch (Exception)
        {
        }
    }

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

public partial class MainViewModel(IVaultService vault, IQuickSearchService search, IWebsiteIconService? websiteIcons = null) : ObservableObject
{
    private const int PageSize = 5;
    private int _currentPage = 1;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private CredentialKind _selectedKind = CredentialKind.Website;

    [ObservableProperty]
    private CredentialListItemViewModel? _selectedRecord;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private int _totalCount;

    public ObservableCollection<CredentialListItemViewModel> VisibleRecords { get; } = [];
    public bool HasRecords => TotalCount > 0;
    public bool IsWebsiteSelected => SelectedKind == CredentialKind.Website;
    public bool IsApplicationSelected => SelectedKind == CredentialKind.Application;
    public bool IsOtherSelected => SelectedKind == CredentialKind.Other;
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

    partial void OnSelectedKindChanged(CredentialKind value)
    {
        _currentPage = 1;
        NotifyKindSelectionChanged();
        Refresh();
    }

    public void SelectKind(CredentialKind kind)
    {
        if (SelectedKind == kind)
        {
            NotifyKindSelectionChanged();
            return;
        }

        SelectedKind = kind;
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
        IReadOnlyList<CredentialRecord> matches = vault.IsUnlocked
            ? search.Search(vault.Records, SearchText, int.MaxValue)
                .Where(record => record.Metadata.Kind == SelectedKind)
                .ToArray()
            : [];
        TotalCount = matches.Count;
        _currentPage = Math.Clamp(_currentPage, 1, Math.Max(1, TotalPages));

        VisibleRecords.Clear();
        foreach (var record in matches.Skip((_currentPage - 1) * PageSize).Take(PageSize))
        {
            var item = new CredentialListItemViewModel(record, websiteIcons);
            VisibleRecords.Add(item);
            _ = item.LoadWebsiteIconAsync();
        }

        SelectedRecord = selectedId is null ? null : VisibleRecords.FirstOrDefault(item => item.Record.Id == selectedId);
        OnPropertyChanged(nameof(HasRecords));
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(TotalPages));
        OnPropertyChanged(nameof(PageLabel));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
    }

    private void NotifyKindSelectionChanged()
    {
        OnPropertyChanged(nameof(IsWebsiteSelected));
        OnPropertyChanged(nameof(IsApplicationSelected));
        OnPropertyChanged(nameof(IsOtherSelected));
    }
}
