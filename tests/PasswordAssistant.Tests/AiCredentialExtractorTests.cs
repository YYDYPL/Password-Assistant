using System.Net;
using System.Text;
using System.Text.Json;
using PasswordAssistant.App.Models;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.Tests;

public sealed class AiCredentialExtractorTests
{
    private static readonly AiProviderSettings Settings = new("https://ai.example.invalid/v1/chat/completions", "vision-test", "test-key", 10);

    [Fact]
    public async Task Extract_ParsesValidJsonFromCompatibleEnvelope()
    {
        var output = ResultJson(password: "Visible-Password-42");
        var extractor = CreateExtractor((_, _) => JsonResponse(output));

        var result = await extractor.ExtractAsync([1, 2, 3], Settings);

        Assert.Equal("Example", result.ServiceName);
        Assert.Equal("Visible-Password-42", result.Password);
        Assert.Equal(0.91, result.Confidence);
    }

    [Fact]
    public async Task Extract_NullsMaskedPasswordAndAddsWarning()
    {
        var extractor = CreateExtractor((_, _) => JsonResponse(ResultJson(password: "••••••")));

        var result = await extractor.ExtractAsync([1], Settings);

        Assert.Null(result.Password);
        Assert.Contains(Assert.IsType<List<string>>(result.Warnings), warning => warning.Contains("遮挡", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Extract_AcceptsMissingAndAdditionalFields()
    {
        var partial = "```json\n{\"username\":\"partial-user\",\"extra\":\"ignored\"}\n```";
        var extractor = CreateExtractor((_, _) => JsonResponse(partial));

        var result = await extractor.ExtractAsync([1], Settings);

        Assert.Equal("partial-user", result.Username);
        Assert.Equal(string.Empty, result.ServiceName);
        Assert.Equal(string.Empty, result.Url);
        Assert.Null(result.Password);
        Assert.Empty(Assert.IsType<List<string>>(result.Tags));
    }

    [Fact]
    public async Task Extract_RequestsSimplifiedChineseNotesTagsAndWarnings()
    {
        string? requestBody = null;
        var extractor = CreateExtractor(async (request, token) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(token);
            return await JsonResponse(ResultJson(password: null));
        });

        await extractor.ExtractAsync([1], Settings);

        Assert.Contains("Always write notes, tags, and warnings in Simplified Chinese", requestBody, StringComparison.Ordinal);
        Assert.Contains("Return notes, tags, and warnings in Simplified Chinese", requestBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Extract_DoesNotRetryHttpFailure()
    {
        var calls = 0;
        var extractor = CreateExtractor((_, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        });

        await Assert.ThrowsAsync<AiExtractionException>(() => extractor.ExtractAsync([1], Settings));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Extract_UsesBackupProviderAfterPrimaryFailure()
    {
        var calls = 0;
        var settings = Settings with
        {
            BackupEndpoint = "https://backup.example.invalid/v1/chat/completions",
            BackupModel = "backup-vision",
            BackupApiKey = "backup-key"
        };
        var extractor = CreateExtractor((_, _) =>
        {
            calls++;
            return calls == 1
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway))
                : JsonResponse(ResultJson(password: "from-backup"));
        });

        var result = await extractor.ExtractAsync([1], settings);

        Assert.Equal(2, calls);
        Assert.Equal("from-backup", result.Password);
        Assert.Contains(result.Warnings!, warning => warning.Contains("备用模型", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Extract_HonorsCallerCancellation()
    {
        var extractor = CreateExtractor(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => extractor.ExtractAsync([1], Settings, cancellation.Token));
    }

    private static AiCredentialExtractor CreateExtractor(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) =>
        new(() => new HttpClient(new StubHandler(handler), disposeHandler: true));

    private static Task<HttpResponseMessage> JsonResponse(string content)
    {
        var envelope = JsonSerializer.Serialize(new
        {
            id = "response-id",
            choices = new[] { new { index = 0, message = new { role = "assistant", content }, finish_reason = "stop" } },
            usage = new { total_tokens = 123 }
        });
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(envelope, Encoding.UTF8, "application/json")
        });
    }

    private static string ResultJson(string? password) => JsonSerializer.Serialize(new
    {
        serviceName = "Example",
        kind = "website",
        url = "https://example.invalid",
        username = "user@example.invalid",
        password,
        notes = "",
        tags = new[] { "test" },
        confidence = 0.91,
        warnings = Array.Empty<string>()
    });

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => handler(request, cancellationToken);
    }
}
