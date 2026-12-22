using System.Net;
using JetBrainsLicenseServer.Tests.TestSupport;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class ProductsPageTests : IClassFixture<TestWebAppFactory>
{
    private readonly HttpClient _client;

    public ProductsPageTests(TestWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetProductsPage_RendersCatalogCardsAndSearchField()
    {
        HttpResponseMessage response = await _client.GetAsync("/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("产品 · JetBrains 激活助手", html, StringComparison.Ordinal);
        Assert.Contains("共 20 个产品", html, StringComparison.Ordinal);
        Assert.Contains("class=\"products\"", html, StringComparison.Ordinal);
        int containerIndex = html.IndexOf("class=\"products\"", StringComparison.Ordinal);
        Assert.True(
            html.IndexOf("class=\"search-bar-input\"", containerIndex, StringComparison.Ordinal) > containerIndex,
            "搜索框须位于 .products 容器内（jls.focusSelector 选择器契约）");
        Assert.Contains("class=\"search-bar-input\"", html, StringComparison.Ordinal);
        Assert.Contains("type=\"search\"", html, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"搜索产品名称或产品代码\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"搜索产品\"", html, StringComparison.Ordinal);
        Assert.Contains("IntelliJ IDEA", html, StringComparison.Ordinal);
        Assert.Equal(20, CountOccurrences(html, "class=\"product-card\""));
        Assert.DoesNotContain("没有匹配的产品", html, StringComparison.Ordinal);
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
