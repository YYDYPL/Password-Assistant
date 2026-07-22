using PasswordAssistant.App.Services;

namespace PasswordAssistant.Tests;

public sealed class ApplicationSettingsServiceTests
{
    [Fact]
    public void Save_AllowsDisablingAutomaticLock()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"PasswordAssistant.Tests.{Guid.NewGuid():N}");
        var service = new ApplicationSettingsService(Path.Combine(directory, "app-settings.json"));

        try
        {
            service.Save(new ApplicationSettings(AutoLockMinutes: 0));

            Assert.Equal(0, service.Load().AutoLockMinutes);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}
