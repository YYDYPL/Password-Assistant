using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.Tests;

public sealed class QuickSearchServiceTests
{
    private readonly QuickSearchService _search = new();

    [Fact]
    public void Search_PrioritizesExactNameThenPrefix()
    {
        var records = new[]
        {
            Record("GitHub Enterprise", "https://github.example", "alice", ["work"]),
            Record("GitHub", "https://github.com", "bob", ["code"]),
            Record("Other", "https://not-github.example", "github-user", [])
        };

        var result = _search.Search(records, "github");

        Assert.Equal("GitHub", result[0].Metadata.ServiceName);
        Assert.Equal("GitHub Enterprise", result[1].Metadata.ServiceName);
    }

    [Fact]
    public void FindDuplicate_NormalizesWwwHostAndUsernameCase()
    {
        var existing = Record("Example", "https://www.example.com/login", "Alice", []);
        var draft = new CredentialDraft(
            new CredentialMetadata("Example Site", CredentialKind.Website, "https://example.com", "alice", []),
            new CredentialSecret("password", string.Empty));

        Assert.Equal(existing.Id, _search.FindDuplicate([existing], draft)?.Id);
    }

    [Fact]
    public void Search_EmptyQueryUsesRecentOrder()
    {
        var old = Record("Old", "old", "a", []) with { LastUsedAt = DateTimeOffset.UtcNow.AddDays(-2) };
        var recent = Record("Recent", "recent", "b", []) with { LastUsedAt = DateTimeOffset.UtcNow };

        Assert.Equal(recent.Id, _search.Search([old, recent], string.Empty)[0].Id);
    }

    private static CredentialRecord Record(string name, string target, string username, IReadOnlyList<string> tags) =>
        new(Guid.NewGuid(), 1, new CredentialMetadata(name, CredentialKind.Website, target, username, tags), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null);
}
