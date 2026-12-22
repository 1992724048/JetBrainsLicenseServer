using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace JetBrainsLicenseServer.Core.Protocol;

public static class LicenseServerSignatures
{
    private const string ConfirmationStampAlgorithm = "SHA1withRSA";
    private const string LeaseSignatureAlgorithm = "SHA512withRSA";

    public static string SignContent(string content, RSA privateKey, HashAlgorithmName algorithm)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(privateKey);

        byte[] signature = privateKey.SignData(
            Encoding.UTF8.GetBytes(content),
            algorithm,
            RSASignaturePadding.Pkcs1);
        return Convert.ToBase64String(signature);
    }

    public static string ConfirmationStamp(RSA privateKey, byte[] serverChildCaDer, string? machineId, long timestampMs)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        ArgumentNullException.ThrowIfNull(serverChildCaDer);

        string content = string.Create(
            CultureInfo.InvariantCulture,
            $"{timestampMs}:{machineId ?? "null"}");
        string signature = SignContent(content, privateKey, HashAlgorithmName.SHA1);
        string certificate = Convert.ToBase64String(serverChildCaDer);
        return $"{content}:{ConfirmationStampAlgorithm}:{signature}:{certificate}";
    }

    public static string LeaseSignature(RSA privateKey, byte[] codeCaDer)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        ArgumentNullException.ThrowIfNull(codeCaDer);

        string signature = SignContent(LicenseServerConstants.LeaseContent, privateKey, HashAlgorithmName.SHA512);
        string certificate = Convert.ToBase64String(codeCaDer);
        return $"{LeaseSignatureAlgorithm}-{signature}-{certificate}";
    }
}
