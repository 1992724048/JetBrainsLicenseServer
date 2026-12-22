using System.Net;
using JetBrainsLicenseServer.Tests.TestSupport;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class HomePageTests : IClassFixture<TestWebAppFactory>
{
    private readonly HttpClient _client;

    public HomePageTests(TestWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetHomePage_RendersKeyCopyAndSections()
    {
        HttpResponseMessage response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("欢迎使用 JetBrains 激活助手", html, StringComparison.Ordinal);
        Assert.Contains("当前配置", html, StringComparison.Ordinal);
        Assert.Contains("修改配置", html, StringComparison.Ordinal);
        Assert.Contains("ja-netfilter 代理工具", html, StringComparison.Ordinal);
        Assert.Contains("下载 ja-netfilter", html, StringComparison.Ordinal);
        Assert.Contains("两种激活方式", html, StringComparison.Ordinal);
        Assert.Contains("激活码激活", html, StringComparison.Ordinal);
        Assert.Contains("服务器激活", html, StringComparison.Ordinal);
        Assert.Contains("选择激活方式，立即开始", html, StringComparison.Ordinal);
        Assert.DoesNotContain("sponsor", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("赞助", html, StringComparison.Ordinal);
    }
}
