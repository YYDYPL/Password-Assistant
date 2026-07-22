using System.Text;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.Tests;

public sealed class BrowserCsvImportServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "PasswordAssistant.BrowserImport.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Read_ImportsChromeCsvWithQuotedFields()
    {
        var path = Write("name,url,username,password,note\nExample,https://www.example.com/login,user@example.com,p@ss,\"中文,备注\"\n");

        var result = new BrowserCsvImportService().Read(path);

        var draft = Assert.Single(result.Credentials);
        Assert.Equal("Example", draft.Metadata.ServiceName);
        Assert.Equal("user@example.com", draft.Metadata.Username);
        Assert.Equal("p@ss", draft.Secret.Password);
        Assert.Equal("中文,备注", draft.Secret.Notes);
    }

    [Fact]
    public void Read_ImportsFirefoxCsvAndDerivesNameFromUrl()
    {
        var path = Write("url,username,password,httpRealm\nhttps://accounts.example.org/signin,firefox-user,secret,\n");

        var draft = Assert.Single(new BrowserCsvImportService().Read(path).Credentials);

        Assert.Equal("accounts.example.org", draft.Metadata.ServiceName);
        Assert.Contains("浏览器导入", draft.Metadata.Tags);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); } catch { }
    }

    private string Write(string content)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "passwords.csv");
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }
}
