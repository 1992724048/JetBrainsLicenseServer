using System.Net;
using JetBrainsLicenseServer.Tests.TestSupport;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class UiShellTests : IClassFixture<TestWebAppFactory>
{
    private static readonly string[] _forbiddenCdnMarkers =
    [
        "unpkg",
        "cdnjs",
        "googleapis",
        "fonts.google",
        "tailwind",
    ];

    private readonly HttpClient _client;

    public UiShellTests(TestWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/products")]
    [InlineData("/plugins")]
    [InlineData("/sponsor")]
    public async Task GetPage_ServesHtmlShellWithoutExternalCdn(string path)
    {
        HttpResponseMessage response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = await response.Content.ReadAsStringAsync();
        Assert.Contains("class=\"skip-link\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"main-content\"", html, StringComparison.Ordinal);
        Assert.Contains("data-theme-toggle", html, StringComparison.Ordinal);
        foreach (string marker in _forbiddenCdnMarkers)
        {
            Assert.DoesNotContain(marker, html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task GetHomePage_MarksDecorativeListsAsLists()
    {
        string html = WebUtility.HtmlDecode(await _client.GetStringAsync("/"));

        Assert.Equal(4, CountOccurrences(html, "role=\"list\""));
        Assert.Contains("<h1 class=\"display\" tabindex=\"-1\">欢迎使用 JetBrains 激活助手</h1>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetInteropScript_ExposesModalAndThemeApis()
    {
        HttpResponseMessage response = await _client.GetAsync("/js/interop.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string script = await response.Content.ReadAsStringAsync();
        Assert.Contains("openModal", script, StringComparison.Ordinal);
        Assert.Contains("closeModal", script, StringComparison.Ordinal);
        Assert.Contains("[data-theme-toggle]", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetHomePage_LinksAppFaviconFiles()
    {
        string html = await _client.GetStringAsync("/");
        Assert.Contains("<link rel=\"icon\" href=\"/img/favicon.ico\" sizes=\"any\">", html, StringComparison.Ordinal);
        Assert.Contains("<link rel=\"icon\" type=\"image/png\" href=\"/img/favicon.png\">", html, StringComparison.Ordinal);

        HttpResponseMessage icoResponse = await _client.GetAsync("/img/favicon.ico");
        Assert.Equal(HttpStatusCode.OK, icoResponse.StatusCode);
        Assert.NotEmpty(await icoResponse.Content.ReadAsByteArrayAsync());

        HttpResponseMessage pngResponse = await _client.GetAsync("/img/favicon.png");
        Assert.Equal(HttpStatusCode.OK, pngResponse.StatusCode);
        Assert.NotEmpty(await pngResponse.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task GetStylesheets_KeepReducedMotionAndResponsiveBreaks()
    {
        string appCss = await _client.GetStringAsync("/css/app.css");
        string componentsCss = await _client.GetStringAsync("/css/components.css");
        string productsCss = await _client.GetStringAsync("/css/products.css");
        string pluginsCss = await _client.GetStringAsync("/css/plugins.css");
        string sponsorCss = await _client.GetStringAsync("/css/sponsor.css");

        Assert.Contains("prefers-reduced-motion: reduce", appCss, StringComparison.Ordinal);
        Assert.Contains("html[data-theme=\"dark\"] .theme-icon-dark", componentsCss, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 720px)", productsCss, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 720px)", pluginsCss, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 720px)", sponsorCss, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
