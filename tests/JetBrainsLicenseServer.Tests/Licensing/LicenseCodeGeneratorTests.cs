using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Core.Licensing;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Licensing;

public sealed class LicenseCodeGeneratorTests
{
    private const string ExpectedMetadata = "0120230914PSAX000005";

    // 共享一次 RSA-4096 密钥与证书生成（进程级夹具不 Dispose，避免逐个测试重生成拖慢套件）
    private static readonly Lazy<SharedFixture> _sharedFixture = new(
        () =>
        {
            TempExternal temp = new();
            CertificateService certificates = new(temp.Paths, NullLogger<CertificateService>.Instance);
            certificates.EnsureCertificates();
            return new SharedFixture(temp, new LicenseCodeGenerator(certificates));
        },
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static LicenseCodeGenerator Generator => _sharedFixture.Value.Generator;

    private static TempExternal SharedTemp => _sharedFixture.Value.Temp;

    [Fact]
    public void Generate_ProducesFourSegmentCode_WithVerifiableSignature()
    {
        LicenseCodeGenerator generator = Generator;

        string code = generator.Generate(["II"], "BlueSky Technology", "张三", new DateOnly(2027, 12, 22));

        string[] parts = code.Split('-');
        Assert.Equal(4, parts.Length);
        Assert.Matches("^[0-9a-f]{32}$", parts[0]);

        byte[] jsonBytes = Convert.FromBase64String(parts[1]);
        using JsonDocument document = JsonDocument.Parse(jsonBytes);
        JsonElement root = document.RootElement;

        Assert.Equal(
            ["licenseId", "licenseeName", "assigneeName", "products", "metadata"],
            root.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(parts[0], root.GetProperty("licenseId").GetString());
        Assert.Equal("BlueSky Technology", root.GetProperty("licenseeName").GetString());
        Assert.Equal("张三", root.GetProperty("assigneeName").GetString());
        Assert.Equal(ExpectedMetadata, root.GetProperty("metadata").GetString());

        JsonElement product = Assert.Single(root.GetProperty("products").EnumerateArray());
        Assert.Equal(
            ["code", "fallbackDate", "paidUpTo"],
            product.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal("II", product.GetProperty("code").GetString());
        Assert.Equal("2027-12-22", product.GetProperty("fallbackDate").GetString());
        Assert.Equal("2027-12-22", product.GetProperty("paidUpTo").GetString());

        byte[] signature = Convert.FromBase64String(parts[2]);
        using RSA publicKey = RSA.Create();
        publicKey.ImportFromPem(File.ReadAllText(SharedTemp.Paths.PublicKeyPath));
        Assert.True(publicKey.VerifyData(jsonBytes, signature, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1));

        Assert.Equal(Convert.ToBase64String(CertTestUtil.ReadCertDer(SharedTemp.Paths.CodeCaPath)), parts[3]);
    }

    [Fact]
    public void Generate_UsesSameExpiryForEveryProduct()
    {
        LicenseCodeGenerator generator = Generator;

        string code = generator.Generate(["II", "PS"], "BlueSky Technology", "张三", new DateOnly(2026, 1, 5));

        using JsonDocument document = DecodeLicensePart(code);
        JsonElement[] products = document.RootElement.GetProperty("products").EnumerateArray().ToArray();
        Assert.Equal(2, products.Length);
        Assert.Equal("II", products[0].GetProperty("code").GetString());
        Assert.Equal("PS", products[1].GetProperty("code").GetString());
        foreach (JsonElement product in products)
        {
            Assert.Equal("2026-01-05", product.GetProperty("fallbackDate").GetString());
            Assert.Equal("2026-01-05", product.GetProperty("paidUpTo").GetString());
        }
    }

    [Fact]
    public void Generate_EscapesSpecialCharactersInLicenseeName()
    {
        LicenseCodeGenerator generator = Generator;
        const string licenseeName = "张三 \"AI\" & <Co>";

        string code = generator.Generate(["II"], licenseeName, "李四 & <Dev>", new DateOnly(2027, 12, 22));

        byte[] jsonBytes = Convert.FromBase64String(code.Split('-')[1]);
        string json = Encoding.UTF8.GetString(jsonBytes);
        Assert.Contains("\"licenseeName\":\"张三 \\\"AI\\\" & <Co>\"", json);
        Assert.DoesNotContain("\\u", json);

        using JsonDocument document = JsonDocument.Parse(jsonBytes);
        Assert.Equal(licenseeName, document.RootElement.GetProperty("licenseeName").GetString());
        Assert.Equal("李四 & <Dev>", document.RootElement.GetProperty("assigneeName").GetString());
    }

    [Fact]
    public void Generate_ProducesDistinctLicenseIds_AcrossCalls()
    {
        LicenseCodeGenerator generator = Generator;
        DateOnly expiryDate = new(2027, 12, 22);

        string first = generator.Generate(["II"], "BlueSky Technology", "张三", expiryDate);
        string second = generator.Generate(["II"], "BlueSky Technology", "张三", expiryDate);

        string firstLicenseId = first.Split('-')[0];
        string secondLicenseId = second.Split('-')[0];
        Assert.Matches("^[0-9a-f]{32}$", firstLicenseId);
        Assert.Matches("^[0-9a-f]{32}$", secondLicenseId);
        Assert.NotEqual(firstLicenseId, secondLicenseId);
    }

    [Fact]
    public void Generate_WithNoProducts_SerializesEmptyProductsArray()
    {
        LicenseCodeGenerator generator = Generator;

        string code = generator.Generate([], "BlueSky Technology", "张三", new DateOnly(2027, 12, 22));

        using JsonDocument document = DecodeLicensePart(code);
        Assert.Equal(0, document.RootElement.GetProperty("products").GetArrayLength());
    }

    [Fact]
    public void Generate_RejectsNullArguments()
    {
        LicenseCodeGenerator generator = Generator;
        DateOnly expiryDate = new(2027, 12, 22);

        Assert.Throws<ArgumentNullException>(() => generator.Generate(null!, "BlueSky", "张三", expiryDate));
        Assert.Throws<ArgumentNullException>(() => generator.Generate(["II"], null!, "张三", expiryDate));
    }

    [Fact]
    public void Generate_WithNullAssigneeName_ThrowsArgumentNullException()
    {
        LicenseCodeGenerator generator = Generator;
        DateOnly expiryDate = new(2027, 12, 22);

        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => generator.Generate(["II"], "BlueSky", null!, expiryDate));
        Assert.Equal("assigneeName", exception.ParamName);
    }

    private static JsonDocument DecodeLicensePart(string code)
    {
        string[] parts = code.Split('-');
        Assert.Equal(4, parts.Length);
        return JsonDocument.Parse(Convert.FromBase64String(parts[1]));
    }

    private sealed record SharedFixture(TempExternal Temp, LicenseCodeGenerator Generator);
}
