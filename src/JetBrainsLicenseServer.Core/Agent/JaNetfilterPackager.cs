using System.Formats.Asn1;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Core.Storage;
using Microsoft.Extensions.Logging;

namespace JetBrainsLicenseServer.Core.Agent;

public sealed class JaNetfilterPackager
{
    private const string Sha256ObjectIdentifier = "2.16.840.1.101.3.4.2.1";
    private const string RsaPublicExponentText = "65537";
    private const int ResultFillingLength = 512;
    private const int ResultFillingOverhead = 3;
    private const string PowerConfSectionMarker = "[Result]";
    private const string PowerConfRuleMarker = "EQUAL,";
    private const string ConfigDirectoryName = "config";
    private const string PowerConfFileName = "power.conf";
    private const string Xbase64ConfFileName = "xbase64.conf";

    private static readonly UTF8Encoding _utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly Lock _initLock = new();

    private readonly ExternalPaths _paths;
    private readonly CertificateService _certificates;
    private readonly string _xbase64Domain;
    private readonly ILogger<JaNetfilterPackager> _logger;

    public JaNetfilterPackager(
        ExternalPaths paths,
        CertificateService certificates,
        string xbase64Domain,
        ILogger<JaNetfilterPackager> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(certificates);
        ArgumentNullException.ThrowIfNull(logger);

        _paths = paths;
        _certificates = certificates;
        _xbase64Domain = xbase64Domain ?? string.Empty;
        _logger = logger;
    }

    private string ConfigDirectory => Path.Combine(_paths.JaNetfilterExtractDirectory, ConfigDirectoryName);

    private string PowerConfPath => Path.Combine(ConfigDirectory, PowerConfFileName);

    private string Xbase64ConfPath => Path.Combine(ConfigDirectory, Xbase64ConfFileName);

    public void EnsureInitialized()
    {
        lock (_initLock)
        {
            bool requiresRepack = false;
            if (!Directory.Exists(_paths.JaNetfilterExtractDirectory))
            {
                ExtractArchive();
                requiresRepack = true;
            }

            bool powerConfInitialized = PowerConfIsInitialized();
            if (!powerConfInitialized)
            {
                WritePowerConf();
                requiresRepack = true;
            }

            if (!powerConfInitialized || !File.Exists(Xbase64ConfPath))
            {
                if (WriteXbase64Conf())
                {
                    requiresRepack = true;
                }
            }

            if (requiresRepack)
            {
                RepackArchive();
            }
        }
    }

    private void ExtractArchive()
    {
        if (!File.Exists(_paths.JaNetfilterZipPath))
        {
            throw new FileNotFoundException(
                $"ja-netfilter archive was not found: {_paths.JaNetfilterZipPath}",
                _paths.JaNetfilterZipPath);
        }

        _logger.LogInformation("解压 ja-netfilter 工具包: {ZipPath}", _paths.JaNetfilterZipPath);
        string extractDirectory = _paths.JaNetfilterExtractDirectory;
        string stagingDirectory = extractDirectory + ".tmp";
        TryDeleteDirectory(stagingDirectory);
        try
        {
            ZipFile.ExtractToDirectory(_paths.JaNetfilterZipPath, stagingDirectory);
            if (Directory.Exists(extractDirectory))
            {
                Directory.Delete(extractDirectory, recursive: true);
            }

            MoveStagingDirectory(stagingDirectory, extractDirectory);
        }
        catch
        {
            TryDeleteDirectory(stagingDirectory);
            throw;
        }
    }

    private static void MoveStagingDirectory(string sourceDirectory, string targetDirectory)
    {
        const int maxAttempts = 5;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(sourceDirectory, targetDirectory);
                return;
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && attempt < maxAttempts)
            {
                // 刚解压的目录可能被安全扫描进程短暂占用，退避重试
                Thread.Sleep(20 * attempt);
            }
        }
    }

    private bool PowerConfIsInitialized()
    {
        if (!File.Exists(PowerConfPath))
        {
            return false;
        }

        string content = File.ReadAllText(PowerConfPath, Encoding.UTF8);
        return content.Contains(PowerConfSectionMarker, StringComparison.Ordinal)
            && content.Contains(PowerConfRuleMarker, StringComparison.Ordinal);
    }

    private void WritePowerConf()
    {
        _logger.LogInformation("生成 power.conf 配置");
        _certificates.EnsureCertificates();
        using CertificateSnapshot snapshot = _certificates.GetSnapshot();

        (BigInteger modulus, BigInteger exponent) = ReadGeneratedPublicKey();
        string activationRule = BuildActivationCodeRule(snapshot.CodeCaDer, modulus, exponent);
        string serverRule = BuildServerRule(snapshot.ServerChildCaDer, activationRule);

        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(PowerConfPath, $"[Result]\n{serverRule}", _utf8NoBom);
    }

    private string BuildActivationCodeRule(byte[] codeCaDer, BigInteger modulus, BigInteger exponent)
    {
        BigInteger signatureValue = ReadCertificateSignatureValue(codeCaDer);
        BigInteger rootModulus = ReadRootModulus(_paths.CodeRootPath);
        BigInteger result = BigInteger.ModPow(signatureValue, exponent, modulus);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"; BlueSky Activation Code \nEQUAL,{signatureValue},{RsaPublicExponentText},{rootModulus}->{result}");
    }

    private string BuildServerRule(byte[] serverChildCaDer, string activationRule)
    {
        (byte[] tbsCertificate, byte[] signature) = ParseCertificate(serverChildCaDer);
        BigInteger signatureValue = new(signature, isUnsigned: true, isBigEndian: true);
        BigInteger rootModulus = ReadRootModulus(_paths.ServerRootPath);
        BigInteger result = ComputeServerRuleResult(tbsCertificate);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{activationRule}\n; BlueSky License Server \nEQUAL,{signatureValue},{RsaPublicExponentText},{rootModulus}->{result}");
    }

    private (BigInteger Modulus, BigInteger Exponent) ReadGeneratedPublicKey()
    {
        using RSA publicKey = RSA.Create();
        publicKey.ImportFromPem(File.ReadAllText(_paths.PublicKeyPath));
        RSAParameters parameters = publicKey.ExportParameters(includePrivateParameters: false);
        return (
            new BigInteger(parameters.Modulus, isUnsigned: true, isBigEndian: true),
            new BigInteger(parameters.Exponent, isUnsigned: true, isBigEndian: true));
    }

    private static BigInteger ReadCertificateSignatureValue(byte[] certificateDer)
    {
        var (_, signature) = ParseCertificate(certificateDer);
        return new BigInteger(signature, isUnsigned: true, isBigEndian: true);
    }

    private static BigInteger ReadRootModulus(string rootCertificatePath)
    {
        using X509Certificate2 rootCertificate = X509Certificate2.CreateFromPem(
            File.ReadAllText(rootCertificatePath));
        using RSA? rootKey = rootCertificate.GetRSAPublicKey();
        if (rootKey is null)
        {
            throw new InvalidOperationException(
                $"Root certificate does not contain an RSA public key: {rootCertificatePath}");
        }

        RSAParameters parameters = rootKey.ExportParameters(includePrivateParameters: false);
        return new BigInteger(parameters.Modulus, isUnsigned: true, isBigEndian: true);
    }

    private static (byte[] TbsCertificate, byte[] Signature) ParseCertificate(byte[] certificateDer)
    {
        var reader = new AsnReader(certificateDer, AsnEncodingRules.DER);
        AsnReader certificate = reader.ReadSequence();
        byte[] tbsCertificate = certificate.ReadEncodedValue().ToArray();
        certificate.ReadEncodedValue();
        byte[] signature = certificate.ReadBitString(out int unusedBitCount);
        certificate.ThrowIfNotEmpty();
        reader.ThrowIfNotEmpty();
        if (unusedBitCount != 0)
        {
            throw new CryptographicException("Certificate signature bit string is not byte aligned.");
        }

        return (tbsCertificate, signature);
    }

    private static BigInteger ComputeServerRuleResult(byte[] tbsCertificate)
    {
        byte[] digest = SHA256.HashData(tbsCertificate);
        byte[] asn1Data = EncodeSha256Digest(digest);
        byte[] filled = FillResult(asn1Data);
        return new BigInteger(filled, isUnsigned: true, isBigEndian: true);
    }

    private static byte[] EncodeSha256Digest(byte[] digest)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(Sha256ObjectIdentifier);
                writer.WriteNull();
            }

            writer.WriteOctetString(digest);
        }

        return writer.Encode();
    }

    private static byte[] FillResult(byte[] asn1Data)
    {
        // 与 Java 原版 filling(target, 512) 一致：01 + ff×N + 00 + data，N = 512 - data 长度 - 3（结果实际 511 字节）
        int fillerCount = ResultFillingLength - asn1Data.Length - ResultFillingOverhead;
        byte[] filled = new byte[1 + fillerCount + 1 + asn1Data.Length];
        filled[0] = 0x01;
        Array.Fill(filled, (byte)0xFF, 1, fillerCount);
        filled[1 + fillerCount] = 0x00;
        asn1Data.CopyTo(filled, 2 + fillerCount);
        return filled;
    }

    private bool WriteXbase64Conf()
    {
        if (string.IsNullOrWhiteSpace(_xbase64Domain))
        {
            _logger.LogWarning("xbase64 域名未配置，跳过 xbase64.conf 生成");
            return false;
        }

        _logger.LogInformation("生成 xbase64.conf 配置，域名: {Domain}", _xbase64Domain);
        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(Xbase64ConfPath, $"[Decoder]\nEQUAL,{_xbase64Domain}->jrebel.com", _utf8NoBom);
        return true;
    }

    private void RepackArchive()
    {
        _logger.LogInformation("重新打包 ja-netfilter 压缩包: {ZipPath}", _paths.JaNetfilterZipPath);
        string temporaryZipPath = _paths.JaNetfilterZipPath + ".tmp";
        try
        {
            File.Delete(temporaryZipPath);
            ZipFile.CreateFromDirectory(
                _paths.JaNetfilterExtractDirectory,
                temporaryZipPath,
                CompressionLevel.Optimal,
                includeBaseDirectory: false);
            File.Move(temporaryZipPath, _paths.JaNetfilterZipPath, overwrite: true);
        }
        finally
        {
            TryDeleteFile(temporaryZipPath);
        }
    }

    internal static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
