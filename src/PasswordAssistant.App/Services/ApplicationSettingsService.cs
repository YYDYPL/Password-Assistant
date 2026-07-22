using System.Text.Json;
using System.Windows.Input;

namespace PasswordAssistant.App.Services;

public sealed record ApplicationSettings(
    string QuickSearchHotkey = "Ctrl+Alt+P",
    string CaptureHotkey = "Ctrl+Alt+S",
    int AutoLockMinutes = 5);

public sealed class ApplicationSettingsService(string settingsPath)
{
    private readonly string _settingsPath = Path.GetFullPath(settingsPath);

    public ApplicationSettings Load()
    {
        try
        {
            return File.Exists(_settingsPath)
                ? JsonSerializer.Deserialize<ApplicationSettings>(File.ReadAllBytes(_settingsPath)) ?? new ApplicationSettings()
                : new ApplicationSettings();
        }
        catch (JsonException)
        {
            return new ApplicationSettings();
        }
    }

    public void Save(ApplicationSettings settings)
    {
        if (!HotkeyGesture.TryParse(settings.QuickSearchHotkey, out _) || !HotkeyGesture.TryParse(settings.CaptureHotkey, out _))
        {
            throw new ArgumentException("快捷键格式无效，例如 Ctrl+Alt+P。");
        }

        if (string.Equals(settings.QuickSearchHotkey, settings.CaptureHotkey, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("快速搜索和截图识别不能使用同一个快捷键。 ");
        }

        if (settings.AutoLockMinutes is < 0 or > 120)
        {
            throw new ArgumentException("自动锁定时间必须在 0 到 120 分钟之间；0 表示关闭。");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        var temporaryPath = _settingsPath + ".tmp";
        File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, _settingsPath, true);
    }
}

public readonly record struct HotkeyGesture(uint Modifiers, Key Key)
{
    public static bool TryParse(string value, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        uint modifiers = 0;
        Key key = Key.None;
        foreach (var part in value.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= 0x0002; break;
                case "alt": modifiers |= 0x0001; break;
                case "shift": modifiers |= 0x0004; break;
                case "win" or "windows": modifiers |= 0x0008; break;
                default:
                    if (!Enum.TryParse(part, true, out key) || key == Key.None)
                    {
                        return false;
                    }
                    break;
            }
        }

        if (key == Key.None || modifiers == 0)
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers | 0x4000, key);
        return true;
    }
}
