using System.Collections.Concurrent;
using System.Net.Http;
using System.Windows.Media.Imaging;

namespace PasswordAssistant.App.Services;

public interface IWebsiteIconService : IDisposable
{
    Task<BitmapSource?> GetIconAsync(string target, CancellationToken cancellationToken = default);
}

public static class WebsiteLink
{
    public static bool TryNormalize(string? target, out Uri uri)
    {
        var value = target?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            uri = null!;
            return false;
        }

        if (!value.Contains("://", StringComparison.Ordinal))
        {
            value = $"https://{value}";
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) &&
            (string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) &&
            !string.IsNullOrWhiteSpace(parsed.Host))
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }

    public static Uri GetFaviconUri(Uri website)
    {
        ArgumentNullException.ThrowIfNull(website);
        return new UriBuilder(website.Scheme, website.Host, website.IsDefaultPort ? -1 : website.Port)
        {
            Path = "/favicon.ico"
        }.Uri;
    }
}

public sealed class WebsiteIconService : IWebsiteIconService
{
    private const int MaxIconBytes = 512 * 1024;
    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, Lazy<Task<BitmapSource?>>> _icons = new(StringComparer.OrdinalIgnoreCase);

    public WebsiteIconService(HttpMessageHandler? handler = null)
    {
        _httpClient = handler is null
            ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }, disposeHandler: true)
            : new HttpClient(handler, disposeHandler: true);
        _httpClient.Timeout = TimeSpan.FromSeconds(6);
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("MonsterPasswordAssistant/1.0");
    }

    public async Task<BitmapSource?> GetIconAsync(string target, CancellationToken cancellationToken = default)
    {
        if (!WebsiteLink.TryNormalize(target, out var website))
        {
            return null;
        }

        var cacheKey = $"{website.Scheme}://{website.IdnHost}:{website.Port}";
        var lazyIcon = _icons.GetOrAdd(
            cacheKey,
            _ => new Lazy<Task<BitmapSource?>>(
                () => DownloadIconAsync(WebsiteLink.GetFaviconUri(website)),
                LazyThreadSafetyMode.ExecutionAndPublication));
        return await lazyIcon.Value.WaitAsync(cancellationToken);
    }

    private async Task<BitmapSource?> DownloadIconAsync(Uri iconUri)
    {
        try
        {
            using var response = await _httpClient.GetAsync(iconUri, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is > MaxIconBytes)
            {
                return null;
            }

            await using var source = await response.Content.ReadAsStreamAsync();
            using var buffer = new MemoryStream();
            var bytes = new byte[16 * 1024];
            int read;
            while ((read = await source.ReadAsync(bytes)) > 0)
            {
                if (buffer.Length + read > MaxIconBytes)
                {
                    return null;
                }

                await buffer.WriteAsync(bytes.AsMemory(0, read));
            }

            return DecodeIcon(buffer.ToArray());
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Dispose() => _httpClient.Dispose();

    private static BitmapSource? DecodeIcon(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 64;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image.PixelWidth > 0 && image.PixelHeight > 0 ? image : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
