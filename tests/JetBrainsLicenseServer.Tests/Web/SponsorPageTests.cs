using System.Net;
using JetBrainsLicenseServer.Tests.TestSupport;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class SponsorPageTests : IClassFixture<TestWebAppFactory>
{
    private static readonly (string Payment, string AmountKey)[] _qrImages =
    [
        ("wx", "10"),
        ("wx", "20"),
        ("wx", "30"),
        ("wx", "50"),
        ("wx", "100"),
        ("wx", "zdy"),
        ("zfb", "10"),
        ("zfb", "20"),
        ("zfb", "30"),
        ("zfb", "50"),
        ("zfb", "100"),
        ("zfb", "zdy"),
    ];

    private readonly HttpClient _client;

    public SponsorPageTests(TestWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetSponsorPage_RendersSixTiersAndThanksCopy()
    {
        HttpResponseMessage response = await _client.GetAsync("/sponsor");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("赞助 · JetBrains 激活助手", html, StringComparison.Ordinal);
        Assert.Contains("感谢您的支持", html, StringComparison.Ordinal);
        Assert.Contains("如果这个项目对您有帮助，请考虑赞助我们的开发工作。", html, StringComparison.Ordinal);
        Assert.Equal(6, CountOccurrences(html, "class=\"sponsor-card\""));
        Assert.Contains("¥10", html, StringComparison.Ordinal);
        Assert.Contains("¥20", html, StringComparison.Ordinal);
        Assert.Contains("¥30", html, StringComparison.Ordinal);
        Assert.Contains("¥50", html, StringComparison.Ordinal);
        Assert.Contains("¥100", html, StringComparison.Ordinal);
        Assert.Contains("一个鸡腿", html, StringComparison.Ordinal);
        Assert.Contains("一杯咖啡", html, StringComparison.Ordinal);
        Assert.Contains("一个汉堡", html, StringComparison.Ordinal);
        Assert.Contains("一份肯德基套餐", html, StringComparison.Ordinal);
        Assert.Contains("一份全家桶", html, StringComparison.Ordinal);
        Assert.Contains("爱心红包", html, StringComparison.Ordinal);
        Assert.Contains("自定义金额", html, StringComparison.Ordinal);
        Assert.Contains("特别感谢", html, StringComparison.Ordinal);
        Assert.DoesNotContain("sponsor-dialog", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSponsorQrImages_ServesTwelveLocalPngs()
    {
        byte[] pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        foreach ((string payment, string amountKey) in _qrImages)
        {
            HttpResponseMessage response = await _client.GetAsync($"/img/sponsor/{payment}/{amountKey}.png");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
            byte[] content = await response.Content.ReadAsByteArrayAsync();
            Assert.True(content.Length > 1000, $"收款码图片 {payment}/{amountKey}.png 字节数过小。");
            Assert.Equal(pngSignature, content[..pngSignature.Length]);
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
