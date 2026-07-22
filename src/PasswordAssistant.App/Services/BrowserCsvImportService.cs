using System.Text;
using Microsoft.VisualBasic.FileIO;
using PasswordAssistant.App.Models;

namespace PasswordAssistant.App.Services;

public sealed record BrowserImportResult(
    IReadOnlyList<CredentialDraft> Credentials,
    IReadOnlyList<string> Warnings);

public interface IBrowserCsvImportService
{
    BrowserImportResult Read(string path);
}

public sealed class BrowserCsvImportService : IBrowserCsvImportService
{
    private static readonly string[] NameHeaders = ["name", "title", "service"];
    private static readonly string[] UrlHeaders = ["url", "origin", "website", "site"];
    private static readonly string[] UsernameHeaders = ["username", "user", "login_username", "login"];
    private static readonly string[] PasswordHeaders = ["password", "login_password", "pass"];
    private static readonly string[] NotesHeaders = ["note", "notes", "comment", "comments"];

    public BrowserImportResult Read(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("找不到浏览器导出的 CSV 文件。", path);

        using var parser = new TextFieldParser(path, Encoding.UTF8, detectEncoding: true)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(DetectDelimiter(path));

        var headers = parser.ReadFields() ?? throw new InvalidDataException("CSV 文件没有表头。");
        var columns = headers
            .Select((header, index) => new { Header = NormalizeHeader(header), Index = index })
            .Where(static column => column.Header.Length > 0)
            .GroupBy(static column => column.Header, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.First().Index, StringComparer.OrdinalIgnoreCase);

        if (!HasAny(columns, UrlHeaders) || !HasAny(columns, PasswordHeaders))
        {
            throw new InvalidDataException("CSV 中未找到网址或密码列。请使用 Chrome、Edge 或 Firefox 的密码导出 CSV。 ");
        }

        var credentials = new List<CredentialDraft>();
        var warnings = new List<string>();
        var rowNumber = 1;
        while (!parser.EndOfData)
        {
            rowNumber++;
            string[]? fields;
            try
            {
                fields = parser.ReadFields();
            }
            catch (MalformedLineException)
            {
                warnings.Add($"第 {rowNumber} 行格式无效，已跳过。");
                continue;
            }

            if (fields is null) continue;
            var url = Read(columns, fields, UrlHeaders);
            var username = Read(columns, fields, UsernameHeaders);
            var password = Read(columns, fields, PasswordHeaders);
            var name = Read(columns, fields, NameHeaders);
            var notes = Read(columns, fields, NotesHeaders);
            if (string.IsNullOrWhiteSpace(name)) name = NameFromUrl(url);
            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(url) &&
                string.IsNullOrWhiteSpace(username) && string.IsNullOrEmpty(password))
            {
                continue;
            }

            credentials.Add(new CredentialDraft(
                new CredentialMetadata(name, CredentialKind.Website, url, username, ["浏览器导入"]),
                new CredentialSecret(password, notes)));
        }

        return new BrowserImportResult(credentials, warnings);
    }

    private static string DetectDelimiter(string path)
    {
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var header = reader.ReadLine() ?? string.Empty;
        var candidates = new[] { ',', ';', '\t' };
        return candidates.OrderByDescending(candidate => CountOutsideQuotes(header, candidate)).First().ToString();
    }

    private static int CountOutsideQuotes(string value, char candidate)
    {
        var quoted = false;
        var count = 0;
        foreach (var character in value)
        {
            if (character == '"') quoted = !quoted;
            if (!quoted && character == candidate) count++;
        }
        return count;
    }

    private static bool HasAny(IReadOnlyDictionary<string, int> columns, IEnumerable<string> aliases) =>
        aliases.Any(columns.ContainsKey);

    private static string Read(IReadOnlyDictionary<string, int> columns, IReadOnlyList<string> fields, IEnumerable<string> aliases)
    {
        foreach (var alias in aliases)
        {
            if (columns.TryGetValue(alias, out var index) && index < fields.Count)
            {
                return fields[index].Trim();
            }
        }
        return string.Empty;
    }

    private static string NameFromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return string.Empty;
        var host = uri.IdnHost;
        return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
    }

    private static string NormalizeHeader(string value) =>
        value.Trim().TrimStart('\uFEFF').ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
}
