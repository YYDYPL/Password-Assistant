using System.Text.Json.Serialization;

namespace PasswordAssistant.App.Models;

public enum CredentialKind
{
    Website,
    Application,
    Other
}

public sealed record CredentialMetadata(
    string ServiceName,
    CredentialKind Kind,
    string Target,
    string Username,
    IReadOnlyList<string> Tags);

public sealed record CredentialSecret(string Password, string Notes);

public sealed record CredentialRecord(
    Guid Id,
    int Version,
    CredentialMetadata Metadata,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? LastUsedAt);

public sealed record CredentialDraft(CredentialMetadata Metadata, CredentialSecret Secret)
{
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Metadata.ServiceName) &&
        string.IsNullOrWhiteSpace(Metadata.Target) &&
        string.IsNullOrWhiteSpace(Metadata.Username) &&
        Metadata.Tags.Count == 0 &&
        string.IsNullOrEmpty(Secret.Password) &&
        string.IsNullOrWhiteSpace(Secret.Notes);
}

public sealed class ExtractionResult
{
    [JsonPropertyName("serviceName")]
    public string? ServiceName { get; init; }

    [JsonPropertyName("kind")]
    public string? Kind { get; init; }

    [JsonPropertyName("url")]
    public string? Url { get; init; }

    [JsonPropertyName("username")]
    public string? Username { get; init; }

    [JsonPropertyName("password")]
    public string? Password { get; init; }

    [JsonPropertyName("notes")]
    public string? Notes { get; init; }

    [JsonPropertyName("tags")]
    public List<string>? Tags { get; init; }

    [JsonPropertyName("confidence")]
    public double? Confidence { get; init; }

    [JsonPropertyName("warnings")]
    public List<string>? Warnings { get; init; }

    public CredentialDraft ToDraft() => new(
        new CredentialMetadata(
            ServiceName?.Trim() ?? string.Empty,
            ParseKind(Kind),
            Url?.Trim() ?? string.Empty,
            Username?.Trim() ?? string.Empty,
            (Tags ?? []).Where(static value => !string.IsNullOrWhiteSpace(value))
                .Select(static value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray()),
        new CredentialSecret(Password ?? string.Empty, Notes?.Trim() ?? string.Empty));

    private static CredentialKind ParseKind(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "website" or "site" or "网站" => CredentialKind.Website,
        "application" or "app" or "应用" => CredentialKind.Application,
        _ => CredentialKind.Other
    };
}

public sealed record AiProviderSettings(string Endpoint, string Model, string ApiKey, int TimeoutSeconds = 45);
