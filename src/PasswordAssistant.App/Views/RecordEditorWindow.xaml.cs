using System.Windows;
using System.Windows.Controls;
using PasswordAssistant.App.Models;

namespace PasswordAssistant.App.Views;

public partial class RecordEditorWindow : Window
{
    private bool _syncingPassword;

    public RecordEditorWindow(CredentialDraft? draft = null, bool isEditing = false)
    {
        InitializeComponent();
        KindBox.ItemsSource = CredentialKindCatalog.All;
        KindBox.SelectedValue = CredentialKind.Website;
        Heading.Text = isEditing ? "编辑凭据" : "新增凭据";
        Title = Heading.Text;
        if (draft is not null)
        {
            ServiceNameBox.Text = draft.Metadata.ServiceName;
            KindBox.SelectedValue = draft.Metadata.Kind;
            TargetBox.Text = draft.Metadata.Target;
            UsernameBox.Text = draft.Metadata.Username;
            PasswordInput.Password = draft.Secret.Password;
            VisiblePasswordInput.Text = draft.Secret.Password;
            TagsBox.Text = string.Join(", ", draft.Metadata.Tags);
            NotesBox.Text = draft.Secret.Notes;
        }
    }

    public CredentialDraft? Result { get; private set; }

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        var metadata = new CredentialMetadata(
            ServiceNameBox.Text.Trim(),
            GetKind(),
            TargetBox.Text.Trim(),
            UsernameBox.Text.Trim(),
            TagsBox.Text.Split([',', '，'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray());
        Result = new CredentialDraft(metadata, new CredentialSecret(PasswordInput.Password, NotesBox.Text.Trim()));
        if (Result.IsEmpty)
        {
            ValidationText.Text = "至少填写一项内容。";
            return;
        }

        DialogResult = true;
    }

    private CredentialKind GetKind() =>
        KindBox.SelectedValue is CredentialKind kind ? kind : CredentialKind.Other;

    private void OnRevealChecked(object sender, RoutedEventArgs eventArgs)
    {
        VisiblePasswordInput.Text = PasswordInput.Password;
        PasswordInput.Visibility = Visibility.Collapsed;
        VisiblePasswordInput.Visibility = Visibility.Visible;
        VisiblePasswordInput.Focus();
        VisiblePasswordInput.CaretIndex = VisiblePasswordInput.Text.Length;
    }

    private void OnRevealUnchecked(object sender, RoutedEventArgs eventArgs)
    {
        PasswordInput.Password = VisiblePasswordInput.Text;
        VisiblePasswordInput.Visibility = Visibility.Collapsed;
        PasswordInput.Visibility = Visibility.Visible;
        PasswordInput.Focus();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingPassword) return;
        _syncingPassword = true;
        VisiblePasswordInput.Text = PasswordInput.Password;
        _syncingPassword = false;
    }

    private void OnVisiblePasswordChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (_syncingPassword) return;
        _syncingPassword = true;
        PasswordInput.Password = VisiblePasswordInput.Text;
        _syncingPassword = false;
    }
}
