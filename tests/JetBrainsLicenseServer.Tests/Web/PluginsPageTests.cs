using System.Net;
using JetBrainsLicenseServer.Tests.TestSupport;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class PluginsPageTests : IClassFixture<TestWebAppFactory>
{
    private readonly HttpClient _client;

    public PluginsPageTests(TestWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetPluginsPage_RendersFirstBatchAndSearchField()
    {
        HttpResponseMessage response = await _client.GetAsync("/plugins");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("插件 · JetBrains 激活助手", html, StringComparison.Ordinal);
        Assert.Contains("共 1009 个插件", html, StringComparison.Ordinal);
        Assert.Contains("class=\"plugins\"", html, StringComparison.Ordinal);
        int containerIndex = html.IndexOf("class=\"plugins\"", StringComparison.Ordinal);
        Assert.True(
            html.IndexOf("class=\"search-bar-input\"", containerIndex, StringComparison.Ordinal) > containerIndex,
            "搜索框须位于 .plugins 容器内（jls.focusSelector 选择器契约）");
        Assert.Contains("class=\"search-bar-input\"", html, StringComparison.Ordinal);
        Assert.Contains("type=\"search\"", html, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"搜索插件名称、产品代码或编号\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"搜索插件\"", html, StringComparison.Ordinal);
        Assert.Contains("Actionate", html, StringComparison.Ordinal);
        Assert.Contains("https://plugins.jetbrains.com/files/26365/689903/icon/default.svg", html, StringComparison.Ordinal);
        Assert.Equal(100, CountOccurrences(html, "class=\"plugin-card\""));
        Assert.Contains("已显示 100 个，共 1009 个", html, StringComparison.Ordinal);
        Assert.Contains("加载更多", html, StringComparison.Ordinal);
        Assert.DoesNotContain("没有匹配的插件", html, StringComparison.Ordinal);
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
