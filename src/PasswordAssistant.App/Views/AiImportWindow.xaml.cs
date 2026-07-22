using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.App.Views;

public partial class AiImportWindow : Window
{
    private readonly CapturedImage _image;
    private readonly AiProviderSettings _settings;
    private readonly IAiCredentialExtractor _extractor;
    private readonly CancellationTokenSource _cancellation = new();
    private bool _syncingPassword;

    public AiImportWindow(CapturedImage image, AiProviderSettings settings, IAiCredentialExtractor extractor)
    {
        InitializeComponent();
        _image = image;
        _settings = settings;
        _extractor = extractor;
        PreviewImage.Source = image.Preview;
    }

    public CredentialDraft? Result { get; private set; }

    private async void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        try
        {
            StatusText.Text = "正在识别…";
            var result = await _extractor.ExtractAsync(_image.PngBytes, _settings, _cancellation.Token);
            Populate(result);
            StatusText.Text = result.Confidence is { } confidence && confidence > 0
                ? $"识别完成，置信度 {confidence:P0}；缺失字段已留空"
                : "识别完成；缺失字段已留空";
            SaveButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "识别已取消。";
        }
        catch (Exception exception)
        {
            StatusText.Text = exception.Message;
            StatusText.Foreground = System.Windows.Media.Brushes.Firebrick;
        }
        finally
        {
            Progress.Visibility = Visibility.Collapsed;
        }
    }

    private void Populate(ExtractionResult result)
    {
        ServiceNameBox.Text = result.ServiceName ?? string.Empty;
        KindBox.SelectedIndex = result.ToDraft().Metadata.Kind switch
        {
            CredentialKind.Website => 0,
            CredentialKind.Application => 1,
            _ => 2
        };
        TargetBox.Text = result.Url ?? string.Empty;
        UsernameBox.Text = result.Username ?? string.Empty;
        PasswordBox.Password = result.Password ?? string.Empty;
        VisiblePasswordBox.Text = result.Password ?? string.Empty;
        TagsBox.Text = string.Join(", ", result.Tags ?? []);
        NotesBox.Text = result.Notes ?? string.Empty;
        if ((result.Warnings?.Count ?? 0) > 0 || string.IsNullOrEmpty(result.Password))
        {
            WarningPanel.Visibility = Visibility.Visible;
            var warnings = result.Warnings?.ToList() ?? [];
            if (string.IsNullOrEmpty(result.Password) && !warnings.Any(value => value.Contains("密码", StringComparison.Ordinal)))
            {
                warnings.Add("未识别到可见的明文密码，请手动填写或留空。 ");
            }
            WarningText.Text = string.Join(Environment.NewLine, warnings);
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        var kind = KindBox.SelectedIndex switch
        {
            0 => CredentialKind.Website,
            1 => CredentialKind.Application,
            _ => CredentialKind.Other
        };
        var metadata = new CredentialMetadata(
            ServiceNameBox.Text.Trim(),
            kind,
            TargetBox.Text.Trim(),
            UsernameBox.Text.Trim(),
            TagsBox.Text.Split([',', '，'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray());
        Result = new CredentialDraft(metadata, new CredentialSecret(PasswordBox.Password, NotesBox.Text.Trim()));
        if (Result.IsEmpty)
        {
            StatusText.Text = "至少填写一项内容后再保存。";
            StatusText.Foreground = System.Windows.Media.Brushes.Firebrick;
            return;
        }

        DialogResult = true;
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs) => _cancellation.Cancel();

    private void OnRevealPasswordChecked(object sender, RoutedEventArgs eventArgs)
    {
        VisiblePasswordBox.Text = PasswordBox.Password;
        PasswordBox.Visibility = Visibility.Collapsed;
        VisiblePasswordBox.Visibility = Visibility.Visible;
        VisiblePasswordBox.Focus();
        VisiblePasswordBox.CaretIndex = VisiblePasswordBox.Text.Length;
    }

    private void OnRevealPasswordUnchecked(object sender, RoutedEventArgs eventArgs)
    {
        PasswordBox.Password = VisiblePasswordBox.Text;
        VisiblePasswordBox.Visibility = Visibility.Collapsed;
        PasswordBox.Visibility = Visibility.Visible;
        PasswordBox.Focus();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_syncingPassword) return;
        _syncingPassword = true;
        VisiblePasswordBox.Text = PasswordBox.Password;
        _syncingPassword = false;
    }

    private void OnVisiblePasswordChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (_syncingPassword) return;
        _syncingPassword = true;
        PasswordBox.Password = VisiblePasswordBox.Text;
        _syncingPassword = false;
    }
}
