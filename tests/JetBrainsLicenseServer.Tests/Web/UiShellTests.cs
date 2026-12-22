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
    public async Task GetPage_ServesHtmlShellWithoutExternalCdn(string path)
    {
        HttpResponseMessage response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("<html lang=\"zh-CN\">", html, StringComparison.Ordinal);
        Assert.Contains("name=\"viewport\"", html, StringComparison.Ordinal);
        Assert.Contains("<base href=\"/\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"skip-link\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"main-content\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"site-nav\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"主导航\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"页脚导航\"", html, StringComparison.Ordinal);
        Assert.Contains("data-theme-toggle", html, StringComparison.Ordinal);
        Assert.Contains("theme-icon-light", html, StringComparison.Ordinal);
        Assert.Contains("theme-icon-dark", html, StringComparison.Ordinal);
        string[] stylesheetOrder =
        [
            "css/tokens",
            "css/app",
            "css/layout",
            "css/buttons",
            "css/components",
            "css/modal",
            "css/home",
            "css/forms",
            "css/catalog",
            "css/products",
            "css/plugins",
        ];
        int previousIndex = -1;
        foreach (string stylesheet in stylesheetOrder)
        {
            Assert.Matches($"href=\"/?{stylesheet}(\\.[a-z0-9]+)?\\.css\"", html);
            int currentIndex = html.IndexOf(stylesheet, StringComparison.Ordinal);
            Assert.True(currentIndex > previousIndex, $"样式表 {stylesheet}.css 缺失或级联顺序错误");
            previousIndex = currentIndex;
        }

        Assert.Matches("src=\"/?js/interop(\\.[a-z0-9]+)?\\.js\"", html);
        int headEnd = html.IndexOf("</head>", StringComparison.Ordinal);
        int initIndex = html.IndexOf("initTheme()", StringComparison.Ordinal);
        Assert.True(headEnd > 0);
        Assert.True(initIndex > 0 && initIndex < headEnd, "主题初始化脚本须在 <head> 内同步执行，保证首帧图标与初始主题一致");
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
    public async Task GetInteropScript_ExposesModalThemeAtomicPrefsAndInertApis()
    {
        HttpResponseMessage response = await _client.GetAsync("/js/interop.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string script = await response.Content.ReadAsStringAsync();
        Assert.Contains("openModal", script, StringComparison.Ordinal);
        Assert.Contains("closeModal", script, StringComparison.Ordinal);
        Assert.Contains("[data-theme-toggle]", script, StringComparison.Ordinal);
        Assert.Contains("prefers-color-scheme", script, StringComparison.Ordinal);
        Assert.Contains("OnThemeChangedAsync", script, StringComparison.Ordinal);
        Assert.Contains("detachThemeListener", script, StringComparison.Ordinal);
        Assert.Contains("setPrefs", script, StringComparison.Ordinal);
        Assert.Contains("RequestCloseFromJsAsync", script, StringComparison.Ordinal);
        Assert.Contains("isComposing", script, StringComparison.Ordinal);
        Assert.Contains("event.shiftKey", script, StringComparison.Ordinal);
        Assert.Contains("markBackgroundInert", script, StringComparison.Ordinal);
        Assert.Contains("releaseBackgroundInert", script, StringComparison.Ordinal);
        Assert.Contains("setAttribute(\"inert\"", script, StringComparison.Ordinal);
        Assert.Contains("removeAttribute(\"inert\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetStylesheets_UseButtonTextTokenAndSingleSecondaryHoverRule()
    {
        string tokensCss = await _client.GetStringAsync("/css/tokens.css");
        string buttonsCss = await _client.GetStringAsync("/css/buttons.css");
        string homeCss = await _client.GetStringAsync("/css/home.css");

        Assert.Contains("--on-rule: #FFFFFF;", tokensCss, StringComparison.Ordinal);
        Assert.Contains("color: var(--on-rule);", buttonsCss, StringComparison.Ordinal);
        Assert.DoesNotContain(".btn-secondary:hover", buttonsCss, StringComparison.Ordinal);
        Assert.Contains("color: var(--on-rule);", homeCss, StringComparison.Ordinal);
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
        string layoutCss = await _client.GetStringAsync("/css/layout.css");
        string componentsCss = await _client.GetStringAsync("/css/components.css");
        string catalogCss = await _client.GetStringAsync("/css/catalog.css");
        string productsCss = await _client.GetStringAsync("/css/products.css");
        string pluginsCss = await _client.GetStringAsync("/css/plugins.css");

        Assert.Contains("prefers-reduced-motion: reduce", appCss, StringComparison.Ordinal);
        Assert.Contains("html[data-theme=\"dark\"] .theme-icon-dark", componentsCss, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 768px)", layoutCss, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 720px)", catalogCss, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 768px)", productsCss, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 768px)", pluginsCss, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetStylesheets_ServeSharedCatalogAndFormStylesInDedicatedFiles()
    {
        string catalogCss = await _client.GetStringAsync("/css/catalog.css");
        string formsCss = await _client.GetStringAsync("/css/forms.css");
        string homeCss = await _client.GetStringAsync("/css/home.css");
        string productsCss = await _client.GetStringAsync("/css/products.css");
        string pluginsCss = await _client.GetStringAsync("/css/plugins.css");

        Assert.Contains(".catalog-grid", catalogCss, StringComparison.Ordinal);
        Assert.Contains(".catalog-empty", catalogCss, StringComparison.Ordinal);
        Assert.Contains(".catalog-more", catalogCss, StringComparison.Ordinal);
        Assert.Contains(".form-field", formsCss, StringComparison.Ordinal);
        Assert.Contains(".form-input", formsCss, StringComparison.Ordinal);
        Assert.Contains(".form-error", formsCss, StringComparison.Ordinal);
        Assert.DoesNotContain(".form-field", homeCss, StringComparison.Ordinal);
        Assert.DoesNotContain(".catalog-", productsCss, StringComparison.Ordinal);
        Assert.DoesNotContain(".catalog-", pluginsCss, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetStylesheets_KeepEachFileWithinFiveHundredLines()
    {
        string[] stylesheets =
        [
            "tokens",
            "app",
            "layout",
            "buttons",
            "components",
            "modal",
            "home",
            "forms",
            "catalog",
            "products",
            "plugins",
        ];

        foreach (string stylesheet in stylesheets)
        {
            string css = await _client.GetStringAsync($"/css/{stylesheet}.css");
            int lineCount = css.Count(character => character == '\n');
            Assert.True(lineCount <= 500, $"{stylesheet}.css 超过 500 行（{lineCount} 行）");
        }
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
