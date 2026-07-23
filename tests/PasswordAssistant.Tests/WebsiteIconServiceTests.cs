using System.Net;
using System.Net.Http;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.Tests;

public sealed class WebsiteIconServiceTests
{
    [Theory]
    [InlineData("example.com", "https://example.com/")]
    [InlineData("http://localhost:8080/login", "http://localhost:8080/login")]
    public void TryNormalize_AcceptsHttpAddresses(string value, string expected)
    {
        var success = WebsiteLink.TryNormalize(value, out var address);

        Assert.True(success);
        Assert.Equal(expected, address.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("file:///C:/passwords.txt")]
    [InlineData("javascript:alert(1)")]
    public void TryNormalize_RejectsNonWebsiteAddresses(string value)
    {
        Assert.False(WebsiteLink.TryNormalize(value, out _));
    }

    [Fact]
    public async Task GetIconAsync_DecodesOriginFaviconAndCachesIt()
    {
        var requests = 0;
        using var service = new WebsiteIconService(new DelegateHandler(request =>
        {
            requests++;
            Assert.Equal("https://example.com/favicon.ico", request.RequestUri!.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(ImageUtilities.CreateSyntheticTestCredential())
            };
        }));

        var first = await service.GetIconAsync("https://example.com/login");
        var second = await service.GetIconAsync("example.com");

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task GetIconAsync_ReturnsNullWhenTheSiteHasNoFavicon()
    {
        using var service = new WebsiteIconService(new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));

        var icon = await service.GetIconAsync("https://example.com");

        Assert.Null(icon);
    }

    [Fact]
    public async Task GetIconAsync_ReturnsNullWhenTheResponseIsNotAnImage()
    {
        using var service = new WebsiteIconService(new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("not an image")
        }));

        var icon = await service.GetIconAsync("https://example.com");

        Assert.Null(icon);
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response(request));
    }
}
