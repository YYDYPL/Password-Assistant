using System.Text.Json.Serialization;

namespace PasswordAssistant.App.Models;

public enum CredentialKind
{
    Website,
    Application,
    Other
}

public sealed record CredentialKindOption(CredentialKind Value, string Label)
{
    public override string ToString() => Label;
}

public static class CredentialKindCatalog
{
    public static IReadOnlyList<CredentialKindOption> All { get; } =
    [
        new(CredentialKind.Website, "网站"),
        new(CredentialKind.Application, "应用"),
        new(CredentialKind.Other, "其他")
    ];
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

public sealed record AiProviderConfiguration(string Endpoint, string Model, string ApiKey);

public sealed record AiProviderSettings(
    string Endpoint,
    string Model,
    string ApiKey,
    int TimeoutSeconds = 45,
    string BackupEndpoint = "",
    string BackupModel = "",
    string BackupApiKey = "")
{
    public AiProviderConfiguration Primary => new(Endpoint, Model, ApiKey);

    public AiProviderConfiguration? Backup =>
        string.IsNullOrWhiteSpace(BackupEndpoint) &&
        string.IsNullOrWhiteSpace(BackupModel) &&
        string.IsNullOrWhiteSpace(BackupApiKey)
            ? null
            : new AiProviderConfiguration(BackupEndpoint, BackupModel, BackupApiKey);
}
