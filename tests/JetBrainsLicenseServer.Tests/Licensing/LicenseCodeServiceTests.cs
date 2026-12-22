using System.Text.Json;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Core.Data;
using JetBrainsLicenseServer.Core.Licensing;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Licensing;

public sealed class LicenseCodeServiceTests
{
    private static readonly DateOnly ExpiryDate = new(2027, 12, 22);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Generate_WithBlankProductCode_IncludesAllProductAndPluginCodesDeduplicated(string? productCode)
    {
        using var temp = new TempExternal();
        LicenseCodeService service = CreateService(temp);
        List<string> expectedCodes = ReadExpectedAllCodes(temp);

        string code = service.Generate(productCode, "BlueSky Technology", "张三", ExpiryDate);

        using JsonDocument document = DecodeLicensePart(code);
        string[] actualCodes = document.RootElement
            .GetProperty("products")
            .EnumerateArray()
            .Select(product => product.GetProperty("code").GetString()!)
            .ToArray();

        Assert.Equal(1029, expectedCodes.Count);
        Assert.Equal(expectedCodes, actualCodes);
    }

    [Fact]
    public void Generate_WithExplicitCommaSeparatedProductCodes_SplitsTrimsAndDeduplicates()
    {
        using var temp = new TempExternal();
        LicenseCodeService service = CreateService(temp);

        string code = service.Generate(" II , PS,II ", "BlueSky Technology", "张三", ExpiryDate);

        using JsonDocument document = DecodeLicensePart(code);
        Assert.Equal(
            ["II", "PS"],
            document.RootElement
                .GetProperty("products")
                .EnumerateArray()
                .Select(product => product.GetProperty("code").GetString()));
    }

    [Fact]
    public void GenerateForPlugin_WithKnownPluginId_UsesCatalogProductCode()
    {
        using var temp = new TempExternal();
        LicenseCodeService service = CreateService(temp);

        string code = service.GenerateForPlugin("25828", "BlueSky Technology", "张三", ExpiryDate);

        using JsonDocument document = DecodeLicensePart(code);
        JsonElement product = Assert.Single(document.RootElement.GetProperty("products").EnumerateArray());
        Assert.Equal("PLOG", product.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("999", "PLUGIN_999")]
    [InlineData("025828", "PLUGIN_025828")]
    [InlineData("abc", "PLUGIN_abc")]
    public void GenerateForPlugin_WithUnknownPluginId_UsesFallbackProductCode(string pluginId, string expectedCode)
    {
        using var temp = new TempExternal();
        LicenseCodeService service = CreateService(temp);

        string code = service.GenerateForPlugin(pluginId, "BlueSky Technology", "张三", ExpiryDate);

        using JsonDocument document = DecodeLicensePart(code);
        JsonElement product = Assert.Single(document.RootElement.GetProperty("products").EnumerateArray());
        Assert.Equal(expectedCode, product.GetProperty("code").GetString());
    }

    [Fact]
    public void GenerateForPlugin_WithBlankPluginProductCode_UsesFallbackProductCode()
    {
        using var temp = new TempExternal();
        File.WriteAllText(
            temp.Paths.PluginJsonPath,
            """
            [
              { "id": 777, "productCode": "", "name": "Blank Plugin", "pricingModel": "PAID", "icon": "" }
            ]
            """);
        LicenseCodeService service = CreateService(temp);

        string code = service.GenerateForPlugin("777", "BlueSky Technology", "张三", ExpiryDate);

        using JsonDocument document = DecodeLicensePart(code);
        JsonElement product = Assert.Single(document.RootElement.GetProperty("products").EnumerateArray());
        Assert.Equal("PLUGIN_777", product.GetProperty("code").GetString());
    }

    [Fact]
    public void GenerateForPlugin_RejectsNullArguments()
    {
        using var temp = new TempExternal();
        LicenseCodeService service = CreateService(temp);

        Assert.Throws<ArgumentNullException>(
            () => service.GenerateForPlugin(null!, "BlueSky Technology", "张三", ExpiryDate));
        Assert.Throws<ArgumentNullException>(
            () => service.GenerateForPlugin("25828", null!, "张三", ExpiryDate));
        Assert.Throws<ArgumentNullException>(
            () => service.GenerateForPlugin("25828", "BlueSky Technology", null!, ExpiryDate));
    }

    [Fact]
    public void Generate_RejectsNullNames()
    {
        using var temp = new TempExternal();
        LicenseCodeService service = CreateService(temp);

        Assert.Throws<ArgumentNullException>(
            () => service.Generate("II", null!, "张三", ExpiryDate));
        Assert.Throws<ArgumentNullException>(
            () => service.Generate("II", "BlueSky Technology", null!, ExpiryDate));
    }

    private static LicenseCodeService CreateService(TempExternal temp)
    {
        CertificateService certificates = new(temp.Paths, NullLogger<CertificateService>.Instance);
        certificates.EnsureCertificates();
        LicenseCodeGenerator generator = new(certificates);
        ProductCatalog products = new(temp.Paths, NullLogger<ProductCatalog>.Instance);
        PluginCatalog plugins = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        return new LicenseCodeService(generator, products, plugins);
    }

    private static List<string> ReadExpectedAllCodes(TempExternal temp)
    {
        List<string> codes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);

        using (JsonDocument productDocument = JsonDocument.Parse(File.ReadAllText(temp.Paths.ProductJsonPath)))
        {
            foreach (JsonElement product in productDocument.RootElement.EnumerateArray())
            {
                string? rawCodes = product.GetProperty("productCode").GetString();
                if (string.IsNullOrWhiteSpace(rawCodes))
                {
                    continue;
                }

                foreach (string part in rawCodes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (seen.Add(part))
                    {
                        codes.Add(part);
                    }
                }
            }
        }

        using (JsonDocument pluginDocument = JsonDocument.Parse(File.ReadAllText(temp.Paths.PluginJsonPath)))
        {
            foreach (JsonElement plugin in pluginDocument.RootElement.EnumerateArray())
            {
                string? rawCode = plugin.GetProperty("productCode").GetString();
                if (!string.IsNullOrWhiteSpace(rawCode) && seen.Add(rawCode))
                {
                    codes.Add(rawCode);
                }
            }
        }

        return codes;
    }

    private static JsonDocument DecodeLicensePart(string code)
    {
        string[] parts = code.Split('-');
        Assert.Equal(4, parts.Length);
        return JsonDocument.Parse(Convert.FromBase64String(parts[1]));
    }
}
