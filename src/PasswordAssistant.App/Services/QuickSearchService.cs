using System.Globalization;
using PasswordAssistant.App.Models;

namespace PasswordAssistant.App.Services;

public interface IQuickSearchService
{
    IReadOnlyList<CredentialRecord> Search(IEnumerable<CredentialRecord> records, string query, int limit = 50);
    CredentialRecord? FindDuplicate(IEnumerable<CredentialRecord> records, CredentialDraft draft, Guid? excludingId = null);
}

public sealed class QuickSearchService : IQuickSearchService
{
    public IReadOnlyList<CredentialRecord> Search(IEnumerable<CredentialRecord> records, string query, int limit = 50)
    {
        var normalizedQuery = Normalize(query);
        if (normalizedQuery.Length == 0)
        {
            return records
                .OrderByDescending(static record => record.LastUsedAt ?? record.UpdatedAt)
                .Take(limit)
                .ToArray();
        }

        return records
            .Select(record => (Record: record, Score: Score(record, normalizedQuery)))
            .Where(static item => item.Score > 0)
            .OrderByDescending(static item => item.Score)
            .ThenByDescending(static item => item.Record.LastUsedAt ?? item.Record.UpdatedAt)
            .Take(limit)
            .Select(static item => item.Record)
            .ToArray();
    }

    public CredentialRecord? FindDuplicate(IEnumerable<CredentialRecord> records, CredentialDraft draft, Guid? excludingId = null)
    {
        var serviceKey = ServiceKey(draft.Metadata);
        var username = Normalize(draft.Metadata.Username);
        return records.FirstOrDefault(record =>
            record.Id != excludingId &&
            ServiceKey(record.Metadata) == serviceKey &&
            Normalize(record.Metadata.Username) == username);
    }

    private static int Score(CredentialRecord record, string query)
    {
        var name = Normalize(record.Metadata.ServiceName);
        var target = Normalize(record.Metadata.Target);
        var username = Normalize(record.Metadata.Username);
        var tags = string.Join(' ', record.Metadata.Tags.Select(Normalize));
        if (name == query) return 100;
        if (name.StartsWith(query, StringComparison.Ordinal)) return 80;
        if (target.StartsWith(query, StringComparison.Ordinal)) return 65;
        if (username.StartsWith(query, StringComparison.Ordinal)) return 55;
        if (name.Contains(query, StringComparison.Ordinal)) return 45;
        if (target.Contains(query, StringComparison.Ordinal)) return 35;
        if (username.Contains(query, StringComparison.Ordinal)) return 30;
        if (tags.Contains(query, StringComparison.Ordinal)) return 20;
        return 0;
    }

    private static string ServiceKey(CredentialMetadata metadata)
    {
        if (metadata.Kind == CredentialKind.Website && Uri.TryCreate(metadata.Target, UriKind.Absolute, out var uri))
        {
            var host = uri.IdnHost;
            return Normalize(host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host);
        }

        return Normalize(string.IsNullOrWhiteSpace(metadata.Target) ? metadata.ServiceName : metadata.Target);
    }

    private static string Normalize(string? value) => (value ?? string.Empty)
        .Trim()
        .ToLower(CultureInfo.InvariantCulture)
        .Normalize(NormalizationForm.FormKC);
}
