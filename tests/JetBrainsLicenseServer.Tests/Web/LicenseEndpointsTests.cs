using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class LicenseEndpointsTests : IClassFixture<TestWebAppFactory>
{
    private const string TextContentType = "text/plain; charset=UTF-8";
    private const string BadRequestContentType = "text/plain; charset=utf-8";
    private const string JsonContentType = "application/json; charset=utf-8";

    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public LicenseEndpointsTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetProducts_ReturnsSeedCatalogAsCamelCaseJson()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonContentType, response.Content.Headers.ContentType?.ToString());
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement[] products = document.RootElement.EnumerateArray().ToArray();
        Assert.Equal(20, products.Length);
        Assert.All(products, product =>
        {
            AssertJsonPropertyNames(product, "name", "productCode", "iconClass");
            Assert.Equal(JsonValueKind.String, product.GetProperty("name").ValueKind);
            Assert.Equal(JsonValueKind.String, product.GetProperty("productCode").ValueKind);
            Assert.Equal(JsonValueKind.String, product.GetProperty("iconClass").ValueKind);
        });
        JsonElement idea = Assert.Single(products, product => product.GetProperty("name").GetString() == "IntelliJ IDEA");
        Assert.Equal("II,PCWMP,PSI", idea.GetProperty("productCode").GetString());
        Assert.Equal("icon-ii", idea.GetProperty("iconClass").GetString());
    }

    [Fact]
    public async Task GetPlugins_ReturnsSeedCatalogAsCamelCaseJson()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/plugins");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonContentType, response.Content.Headers.ContentType?.ToString());
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement[] plugins = document.RootElement.EnumerateArray().ToArray();
        Assert.Equal(1009, plugins.Length);
        Assert.All(plugins, plugin =>
        {
            AssertJsonPropertyNames(plugin, "id", "productCode", "name", "pricingModel", "icon");
            Assert.Equal(JsonValueKind.Number, plugin.GetProperty("id").ValueKind);
            Assert.Equal(JsonValueKind.String, plugin.GetProperty("productCode").ValueKind);
            Assert.Equal(JsonValueKind.String, plugin.GetProperty("name").ValueKind);
            Assert.Equal(JsonValueKind.String, plugin.GetProperty("pricingModel").ValueKind);
            Assert.Equal(JsonValueKind.String, plugin.GetProperty("icon").ValueKind);
        });
        JsonElement logPlugin = Assert.Single(plugins, plugin => plugin.GetProperty("id").GetInt64() == 25828);
        Assert.Equal("PLOG", logPlugin.GetProperty("productCode").GetString());
        Assert.Equal("PAID", logPlugin.GetProperty("pricingModel").GetString());
    }

    [Fact]
    public async Task GetLicenseCode_ReturnsFourSegmentSignedCode()
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/license-code/generate?productCode=II,PS&licenseeName=" + Uri.EscapeDataString("蓝海科技") +
            "&assigneeName=" + Uri.EscapeDataString("张三") + "&expiryDate=2027-12-22");

        string code = await ReadLicenseCodeAsync(response);
        using JsonDocument document = DecodeLicensePart(code);
        JsonElement root = document.RootElement;
        Assert.Equal("蓝海科技", root.GetProperty("licenseeName").GetString());
        Assert.Equal("张三", root.GetProperty("assigneeName").GetString());
        JsonElement[] products = root.GetProperty("products").EnumerateArray().ToArray();
        Assert.Equal(["II", "PS"], products.Select(product => product.GetProperty("code").GetString()));
        Assert.All(products, product =>
        {
            Assert.Equal("2027-12-22", product.GetProperty("fallbackDate").GetString());
            Assert.Equal("2027-12-22", product.GetProperty("paidUpTo").GetString());
        });
        AssertSignatureValid(code);
    }

    [Fact]
    public async Task GetLicenseCode_WithNoProductCode_IncludesCatalogProductsAndPlugins()
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/license-code/generate?licenseeName=BlueSky&assigneeName=Dev&expiryDate=2027-12-22");

        string code = await ReadLicenseCodeAsync(response);
        using JsonDocument document = DecodeLicensePart(code);
        string[] productCodes = document.RootElement
            .GetProperty("products")
            .EnumerateArray()
            .Select(product => product.GetProperty("code").GetString()!)
            .ToArray();
        Assert.Contains("II", productCodes);
        Assert.Contains("PLOG", productCodes);
        Assert.Equal(productCodes.Length, productCodes.Distinct(StringComparer.Ordinal).Count());
        AssertSignatureValid(code);
    }

    [Fact]
    public async Task ApiGenerateLicense_ReturnsSignedCode()
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/api/generateLicense?productCode=WS&licenseeName=BlueSky&assigneeName=Dev&expiryDate=2027-12-22");

        string code = await ReadLicenseCodeAsync(response);
        using JsonDocument document = DecodeLicensePart(code);
        JsonElement product = Assert.Single(document.RootElement.GetProperty("products").EnumerateArray());
        Assert.Equal("WS", product.GetProperty("code").GetString());
        AssertSignatureValid(code);
    }

    [Theory]
    [InlineData("/license-code/generate?assigneeName=Dev&expiryDate=2027-12-22")]
    [InlineData("/license-code/generate?licenseeName=BlueSky&expiryDate=2027-12-22")]
    [InlineData("/license-code/generate?licenseeName=BlueSky&assigneeName=Dev")]
    [InlineData("/license-code/generate?licenseeName=BlueSky&assigneeName=Dev&expiryDate=")]
    [InlineData("/api/generateLicense?assigneeName=Dev&expiryDate=2027-12-22")]
    [InlineData("/api/generateLicense?licenseeName=BlueSky&expiryDate=2027-12-22")]
    [InlineData("/api/generateLicense?licenseeName=BlueSky&assigneeName=Dev")]
    [InlineData("/api/generatePluginLicense?licenseeName=BlueSky&assigneeName=Dev&expiryDate=2027-12-22")]
    [InlineData("/api/generatePluginLicense?pluginId=25828&assigneeName=Dev&expiryDate=2027-12-22")]
    [InlineData("/api/generatePluginLicense?pluginId=25828&licenseeName=BlueSky&expiryDate=2027-12-22")]
    public async Task MissingRequiredParameter_ReturnsBadRequestWithMessage(string url)
    {
        HttpResponseMessage response = await _client.GetAsync(url);

        string message = await ReadBadRequestMessageAsync(response);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Theory]
    [InlineData("2027/12/22")]
    [InlineData("22-12-2027")]
    [InlineData("2027-13-01")]
    [InlineData("2027-2-3")]
    [InlineData("not-a-date")]
    public async Task InvalidExpiryDate_ReturnsBadRequestWithMessage(string expiryDate)
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/license-code/generate?licenseeName=BlueSky&assigneeName=Dev&expiryDate=" +
            Uri.EscapeDataString(expiryDate));

        string message = await ReadBadRequestMessageAsync(response);
        Assert.Contains("expiryDate", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostLicenseCode_WithJsonBody_ReturnsSignedCode()
    {
        using JsonContent content = JsonContent.Create(new
        {
            licenseName = "BlueSky Technology",
            assigneeName = "张三",
            expiryDate = "2027-12-22",
            productCode = "II,PS",
        });

        HttpResponseMessage response = await _client.PostAsync("/license-code/generate", content);

        string code = await ReadLicenseCodeAsync(response);
        using JsonDocument document = DecodeLicensePart(code);
        JsonElement root = document.RootElement;
        Assert.Equal("BlueSky Technology", root.GetProperty("licenseeName").GetString());
        Assert.Equal("张三", root.GetProperty("assigneeName").GetString());
        Assert.Equal(
            ["II", "PS"],
            root.GetProperty("products").EnumerateArray().Select(product => product.GetProperty("code").GetString()));
        AssertSignatureValid(code);
    }

    [Theory]
    [InlineData("""{"assigneeName":"张三","expiryDate":"2027-12-22"}""")]
    [InlineData("""{"licenseName":"BlueSky","expiryDate":"2027-12-22"}""")]
    [InlineData("""{"licenseName":"BlueSky","assigneeName":"张三"}""")]
    [InlineData("""{"licenseName":"","assigneeName":"张三","expiryDate":"2027-12-22"}""")]
    [InlineData("""{"licenseName":"BlueSky","assigneeName":"张三","expiryDate":"bad"}""")]
    [InlineData("""not json""")]
    public async Task PostLicenseCode_WithInvalidBody_ReturnsBadRequestWithMessage(string body)
    {
        using StringContent content = new(body, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await _client.PostAsync("/license-code/generate", content);

        string message = await ReadBadRequestMessageAsync(response);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Fact]
    public async Task PostLicenseCode_MissingLicenseName_ReportsLicenseNameField()
    {
        using StringContent content = new(
            """{"assigneeName":"张三","expiryDate":"2027-12-22"}""",
            Encoding.UTF8,
            "application/json");

        HttpResponseMessage response = await _client.PostAsync("/license-code/generate", content);

        Assert.Equal("缺少必填参数: licenseName", await ReadBadRequestMessageAsync(response));
    }

    [Fact]
    public async Task GetLicenseCode_MissingLicenseeName_ReportsLicenseeNameField()
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/license-code/generate?assigneeName=Dev&expiryDate=2027-12-22");

        Assert.Equal("缺少必填参数: licenseeName", await ReadBadRequestMessageAsync(response));
    }

    [Fact]
    public async Task BadRequest_WithJsonAcceptHeader_StillReturnsPlainText()
    {
        using HttpRequestMessage getRequest = new(
            HttpMethod.Get,
            "/license-code/generate?assigneeName=Dev&expiryDate=2027-12-22");
        getRequest.Headers.Accept.ParseAdd("application/json");
        HttpResponseMessage getResponse = await _client.SendAsync(getRequest);
        Assert.Equal("缺少必填参数: licenseeName", await ReadBadRequestMessageAsync(getResponse));

        using StringContent body = new("""not json""", Encoding.UTF8, "application/json");
        using HttpRequestMessage postRequest = new(HttpMethod.Post, "/license-code/generate")
        {
            Content = body,
        };
        postRequest.Headers.Accept.ParseAdd("application/json");
        HttpResponseMessage postResponse = await _client.SendAsync(postRequest);
        Assert.Equal(
            "请求体必须为 JSON 对象，并包含 licenseName、assigneeName、expiryDate",
            await ReadBadRequestMessageAsync(postResponse));
    }

    [Fact]
    public async Task GeneratePluginLicense_WithUnknownPluginId_UsesPluginPrefixCode()
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/api/generatePluginLicense?pluginId=999999999&licenseeName=BlueSky&assigneeName=Dev&expiryDate=2027-12-22");

        string code = await ReadLicenseCodeAsync(response);
        using JsonDocument document = DecodeLicensePart(code);
        JsonElement product = Assert.Single(document.RootElement.GetProperty("products").EnumerateArray());
        Assert.Equal("PLUGIN_999999999", product.GetProperty("code").GetString());
        AssertSignatureValid(code);
    }

    [Fact]
    public async Task GeneratePluginLicense_WithKnownPluginId_UsesCatalogProductCode()
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/api/generatePluginLicense?pluginId=25828&licenseeName=BlueSky&assigneeName=Dev&expiryDate=2027-12-22");

        string code = await ReadLicenseCodeAsync(response);
        using JsonDocument document = DecodeLicensePart(code);
        JsonElement product = Assert.Single(document.RootElement.GetProperty("products").EnumerateArray());
        Assert.Equal("PLOG", product.GetProperty("code").GetString());
        AssertSignatureValid(code);
    }

    [Fact]
    public async Task JaNetfilter_ReturnsZipAttachmentWithRepackedArchive()
    {
        HttpResponseMessage response = await _client.GetAsync("/ja-netfilter");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/octet-stream", response.Content.Headers.ContentType?.MediaType);
        string disposition = response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty;
        Assert.Contains("attachment", disposition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ja-netfilter.zip", disposition, StringComparison.Ordinal);
        byte[] bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 2);
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(_factory.ExternalRoot, "agent", "ja-netfilter.zip")),
            bytes);
    }

    [Fact]
    public async Task DownloadAgent_RedirectsToJaNetfilterEndpoint()
    {
        using HttpClient nonRedirectingClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        HttpResponseMessage response = await nonRedirectingClient.GetAsync("/api/downloadAgent");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/ja-netfilter", response.Headers.Location?.OriginalString);
    }

    private static async Task<string> ReadBadRequestMessageAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(BadRequestContentType, response.Content.Headers.ContentType?.ToString());
        return await response.Content.ReadAsStringAsync();
    }

    private static void AssertJsonPropertyNames(JsonElement element, params string[] expectedNames)
    {
        string[] actualNames = element.EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedNames.Order(StringComparer.Ordinal).ToArray(), actualNames);
    }

    private static async Task<string> ReadLicenseCodeAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TextContentType, response.Content.Headers.ContentType?.ToString());
        return await response.Content.ReadAsStringAsync();
    }

    private static JsonDocument DecodeLicensePart(string code)
    {
        string[] parts = code.Split('-');
        Assert.Equal(4, parts.Length);
        Assert.Matches("^[0-9a-f]{32}$", parts[0]);
        return JsonDocument.Parse(Convert.FromBase64String(parts[1]));
    }

    private void AssertSignatureValid(string code)
    {
        string[] parts = code.Split('-');
        byte[] jsonBytes = Convert.FromBase64String(parts[1]);
        byte[] signature = Convert.FromBase64String(parts[2]);
        using RSA publicKey = RSA.Create();
        publicKey.ImportFromPem(File.ReadAllText(Path.Combine(_factory.ExternalRoot, "certificate", "public.key")));
        Assert.True(publicKey.VerifyData(jsonBytes, signature, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1));

        string expectedCertificate = Convert.ToBase64String(
            CertTestUtil.ReadCertDer(Path.Combine(_factory.ExternalRoot, "certificate", "code-ca.crt")));
        Assert.Equal(expectedCertificate, parts[3]);
    }
}
