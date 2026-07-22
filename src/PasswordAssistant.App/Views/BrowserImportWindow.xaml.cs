using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.App.Views;

public partial class BrowserImportItemViewModel(CredentialDraft draft) : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected = true;

    [ObservableProperty]
    private string _passwordDisplay = string.IsNullOrEmpty(draft.Secret.Password) ? "（空）" : "••••••••";

    public CredentialDraft Draft { get; } = draft;

    public void SetPasswordVisibility(bool visible) => PasswordDisplay = visible
        ? string.IsNullOrEmpty(Draft.Secret.Password) ? "（空）" : Draft.Secret.Password
        : string.IsNullOrEmpty(Draft.Secret.Password) ? "（空）" : "••••••••";
}

public partial class BrowserImportWindow : Window
{
    public BrowserImportWindow(BrowserImportResult result)
    {
        InitializeComponent();
        foreach (var draft in result.Credentials) Items.Add(new BrowserImportItemViewModel(draft));
        ImportGrid.ItemsSource = Items;
        SummaryText.Text = $"已读取 {Items.Count} 条凭据，请取消不需要导入的项目。";
        if (result.Warnings.Count > 0)
        {
            WarningPanel.Visibility = Visibility.Visible;
            WarningText.Text = string.Join(Environment.NewLine, result.Warnings.Take(4));
        }
    }

    public ObservableCollection<BrowserImportItemViewModel> Items { get; } = [];
    public IReadOnlyList<CredentialDraft> SelectedDrafts { get; private set; } = [];
    public bool UpdateDuplicates => UpdateDuplicatesBox.IsChecked == true;

    private void OnSelectAllChanged(object sender, RoutedEventArgs eventArgs)
    {
        var selected = SelectAllBox.IsChecked == true;
        foreach (var item in Items) item.IsSelected = selected;
    }

    private void OnRevealPasswordsChanged(object sender, RoutedEventArgs eventArgs)
    {
        var visible = RevealPasswordsBox.IsChecked == true;
        foreach (var item in Items) item.SetPasswordVisibility(visible);
    }

    private void OnImportClick(object sender, RoutedEventArgs eventArgs)
    {
        SelectedDrafts = Items.Where(static item => item.IsSelected).Select(static item => item.Draft).ToArray();
        if (SelectedDrafts.Count == 0)
        {
            MessageBox.Show(this, "请至少选择一条凭据。", "浏览器导入", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
    }
}
