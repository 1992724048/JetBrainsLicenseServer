using System.Net;
using System.Text;
using JetBrainsLicenseServer.Core.Data;

namespace JetBrainsLicenseServer.Tests.Data;

public sealed class PluginApiClientTests
{
    [Fact]
    public async Task SearchAsync_RequestsExpectedUrlAndParsesPlugins()
    {
        const string payload = """
            {
              "plugins": [
                { "id": 12798, "name": "(Legacy) Tabnine", "pricingModel": "FREE", "icon": "/files/12798/964375/icon/default.svg", "downloads": 5023860 },
                { "id": 25828, "name": ".log", "pricingModel": "PAID" }
              ],
              "total": 10000
            }
            """;
        StubHttpMessageHandler handler = new(_ => JsonResponse(payload));
        using HttpClient httpClient = new(handler);
        PluginApiClient client = new(httpClient);

        IReadOnlyList<PluginSearchResult> results = await client.SearchAsync(40, 20, CancellationToken.None);

        Assert.Equal(
            "https://plugins.jetbrains.com/api/searchPlugins?max=20&offset=40&orderBy=name",
            Assert.Single(handler.RequestUris).AbsoluteUri);
        Assert.Collection(
            results,
            plugin =>
            {
                Assert.Equal(12798, plugin.Id);
                Assert.Equal("(Legacy) Tabnine", plugin.Name);
                Assert.Equal("FREE", plugin.PricingModel);
                Assert.Equal("/files/12798/964375/icon/default.svg", plugin.Icon);
            },
            plugin =>
            {
                Assert.Equal(25828, plugin.Id);
                Assert.Equal(".log", plugin.Name);
                Assert.Equal("PAID", plugin.PricingModel);
                Assert.Null(plugin.Icon);
            });
    }

    [Fact]
    public async Task SearchAsync_WhenPluginsMissing_ReturnsEmptyList()
    {
        StubHttpMessageHandler handler = new(_ => JsonResponse("""{ "total": 0 }"""));
        using HttpClient httpClient = new(handler);
        PluginApiClient client = new(httpClient);

        IReadOnlyList<PluginSearchResult> results = await client.SearchAsync(0, 20, CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task SearchAsync_WhenResponseNotSuccessful_Throws()
    {
        StubHttpMessageHandler handler = new(_ => JsonResponse("""{ "error": "boom" }""", HttpStatusCode.InternalServerError));
        using HttpClient httpClient = new(handler);
        PluginApiClient client = new(httpClient);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.SearchAsync(0, 20, CancellationToken.None));
    }

    [Fact]
    public async Task GetProductCodeAsync_RequestsExpectedUrlAndParsesProductCode()
    {
        StubHttpMessageHandler handler = new(_ => JsonResponse("""{ "id": 25828, "purchaseInfo": { "productCode": "PLOG" } }"""));
        using HttpClient httpClient = new(handler);
        PluginApiClient client = new(httpClient);

        string? productCode = await client.GetProductCodeAsync(25828, CancellationToken.None);

        Assert.Equal("PLOG", productCode);
        Assert.Equal(
            "https://plugins.jetbrains.com/api/plugins/25828",
            Assert.Single(handler.RequestUris).AbsoluteUri);
    }

    [Theory]
    [InlineData("""{ "id": 1 }""")]
    [InlineData("""{ "id": 1, "purchaseInfo": null }""")]
    [InlineData("""{ "id": 1, "purchaseInfo": {} }""")]
    public async Task GetProductCodeAsync_WhenPurchaseInfoMissing_ReturnsNull(string payload)
    {
        StubHttpMessageHandler handler = new(_ => JsonResponse(payload));
        using HttpClient httpClient = new(handler);
        PluginApiClient client = new(httpClient);

        string? productCode = await client.GetProductCodeAsync(1, CancellationToken.None);

        Assert.Null(productCode);
    }

    [Fact]
    public async Task GetProductCodeAsync_WhenResponseNotSuccessful_Throws()
    {
        StubHttpMessageHandler handler = new(_ => JsonResponse("""{ "error": "not found" }""", HttpStatusCode.NotFound));
        using HttpClient httpClient = new(handler);
        PluginApiClient client = new(httpClient);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetProductCodeAsync(999999, CancellationToken.None));
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public List<Uri> RequestUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri!);
            return Task.FromResult(_responder(request));
        }
    }
}
