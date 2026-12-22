using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using JetBrainsLicenseServer.Core.Certificates;

namespace JetBrainsLicenseServer.Core.Licensing;

public sealed class LicenseCodeGenerator
{
    private const string LicenseMetadata = "0120230914PSAX000005";

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly CertificateService _certificates;

    public LicenseCodeGenerator(CertificateService certificates)
    {
        ArgumentNullException.ThrowIfNull(certificates);

        _certificates = certificates;
    }

    /// <summary>
    /// 生成 {licenseId}-{licenseJsonBase64}-{signatureBase64}-{codeCaDerBase64} 形式的激活码。
    /// </summary>
    public string Generate(IReadOnlyList<string> productCodes, string licenseeName, string assigneeName, DateOnly expiryDate)
    {
        ArgumentNullException.ThrowIfNull(productCodes);
        ArgumentNullException.ThrowIfNull(licenseeName);
        ArgumentNullException.ThrowIfNull(assigneeName);

        string licenseId = Guid.NewGuid().ToString("N");
        string expiryDateText = expiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        List<LicenseProduct> products = productCodes
            .Select(code => new LicenseProduct
            {
                Code = code,
                FallbackDate = expiryDateText,
                PaidUpTo = expiryDateText,
            })
            .ToList();
        LicensePart licensePart = new()
        {
            LicenseId = licenseId,
            LicenseeName = licenseeName,
            AssigneeName = assigneeName,
            Products = products,
            Metadata = LicenseMetadata,
        };

        byte[] licenseJson = JsonSerializer.SerializeToUtf8Bytes(licensePart, _jsonOptions);
        using CertificateSnapshot snapshot = _certificates.GetSnapshot();
        byte[] signature = snapshot.PrivateKey.SignData(licenseJson, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);

        return $"{licenseId}-{Convert.ToBase64String(licenseJson)}-{Convert.ToBase64String(signature)}-{Convert.ToBase64String(snapshot.CodeCaDer)}";
    }
}
