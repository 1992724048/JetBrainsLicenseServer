using System.Formats.Asn1;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using JetBrainsLicenseServer.Core.Agent;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Agent;

public sealed class JaNetfilterPackagerTests
{
    private const string DefaultDomain = "BlueSky.cc";
    private const string RsaPublicExponentText = "65537";

    // SEQUENCE { SEQUENCE { OID 2.16.840.1.101.3.4.2.1, NULL }, OCTET STRING <32 字节 SHA-256 摘要> } 的 DER 前缀
    private static readonly byte[] Sha256DigestAsn1Prefix =
    [
        0x30, 0x31,
        0x30, 0x0d,
        0x06, 0x09, 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x02, 0x01,
        0x05, 0x00,
        0x04, 0x20,
    ];

    [Fact]
    public void EnsureInitialized_ExtractsArchive_GeneratesConfigs_AndRepacksZip()
    {
        using var temp = new TempExternal();

        CreatePackager(temp, DefaultDomain).EnsureInitialized();

        string extractDirectory = temp.Paths.JaNetfilterExtractDirectory;
        Assert.True(Directory.Exists(extractDirectory));

        string powerConfPath = Path.Combine(extractDirectory, "config", "power.conf");
        string xbase64ConfPath = Path.Combine(extractDirectory, "config", "xbase64.conf");
        Assert.True(File.Exists(powerConfPath));
        Assert.True(File.Exists(xbase64ConfPath));
        Assert.Equal("[Decoder]\nEQUAL,BlueSky.cc->jrebel.com", File.ReadAllText(xbase64ConfPath));

        using ZipArchive archive = ZipFile.OpenRead(temp.Paths.JaNetfilterZipPath);
        AssertZipEntryEqualsFile(archive, "config/power.conf", powerConfPath);
        AssertZipEntryEqualsFile(archive, "config/xbase64.conf", xbase64ConfPath);
        AssertZipEntryEqualsFile(archive, "ja-netfilter.jar", Path.Combine(extractDirectory, "ja-netfilter.jar"));
        AssertZipEntryEqualsFile(archive, "plugins/power.jar", Path.Combine(extractDirectory, "plugins", "power.jar"));
        Assert.NotNull(archive.GetEntry("README.pdf"));
        Assert.DoesNotContain(
            archive.Entries,
            entry => entry.FullName.StartsWith("ja-netfilter/", StringComparison.Ordinal));
        Assert.False(File.Exists(temp.Paths.JaNetfilterZipPath + ".tmp"));
    }

    [Fact]
    public void EnsureInitialized_IsIdempotent_WhenAlreadyInitialized()
    {
        using var temp = new TempExternal();
        JaNetfilterPackager packager = CreatePackager(temp, DefaultDomain);
        packager.EnsureInitialized();

        string extractDirectory = temp.Paths.JaNetfilterExtractDirectory;
        string powerConfPath = Path.Combine(extractDirectory, "config", "power.conf");
        string xbase64ConfPath = Path.Combine(extractDirectory, "config", "xbase64.conf");
        string markerPath = Path.Combine(extractDirectory, "marker.txt");
        File.WriteAllText(markerPath, "keep");
        byte[] powerConfBefore = File.ReadAllBytes(powerConfPath);
        byte[] xbase64ConfBefore = File.ReadAllBytes(xbase64ConfPath);

        packager.EnsureInitialized();

        Assert.True(File.Exists(markerPath));
        Assert.Equal(powerConfBefore, File.ReadAllBytes(powerConfPath));
        Assert.Equal(xbase64ConfBefore, File.ReadAllBytes(xbase64ConfPath));

        using ZipArchive archive = ZipFile.OpenRead(temp.Paths.JaNetfilterZipPath);
        Assert.Null(archive.GetEntry("marker.txt"));
    }

    [Fact]
    public void EnsureInitialized_RegeneratesMissingConfigFiles()
    {
        using var temp = new TempExternal();
        JaNetfilterPackager packager = CreatePackager(temp, DefaultDomain);
        packager.EnsureInitialized();

        string extractDirectory = temp.Paths.JaNetfilterExtractDirectory;
        string powerConfPath = Path.Combine(extractDirectory, "config", "power.conf");
        string xbase64ConfPath = Path.Combine(extractDirectory, "config", "xbase64.conf");
        byte[] powerConfBefore = File.ReadAllBytes(powerConfPath);
        byte[] xbase64ConfBefore = File.ReadAllBytes(xbase64ConfPath);

        File.Delete(powerConfPath);
        File.Delete(xbase64ConfPath);
        packager.EnsureInitialized();

        Assert.Equal(powerConfBefore, File.ReadAllBytes(powerConfPath));
        Assert.Equal(xbase64ConfBefore, File.ReadAllBytes(xbase64ConfPath));

        using ZipArchive archive = ZipFile.OpenRead(temp.Paths.JaNetfilterZipPath);
        AssertZipEntryEqualsFile(archive, "config/power.conf", powerConfPath);
        AssertZipEntryEqualsFile(archive, "config/xbase64.conf", xbase64ConfPath);
    }

    [Fact]
    public void EnsureInitialized_RegeneratesXbase64Conf_WhenOnlyItIsMissing()
    {
        using var temp = new TempExternal();
        JaNetfilterPackager packager = CreatePackager(temp, "Test.cc");
        packager.EnsureInitialized();

        string extractDirectory = temp.Paths.JaNetfilterExtractDirectory;
        string powerConfPath = Path.Combine(extractDirectory, "config", "power.conf");
        string xbase64ConfPath = Path.Combine(extractDirectory, "config", "xbase64.conf");
        byte[] powerConfBefore = File.ReadAllBytes(powerConfPath);

        File.Delete(xbase64ConfPath);
        packager.EnsureInitialized();

        Assert.Equal("[Decoder]\nEQUAL,Test.cc->jrebel.com", File.ReadAllText(xbase64ConfPath));
        Assert.Equal(powerConfBefore, File.ReadAllBytes(powerConfPath));

        using ZipArchive archive = ZipFile.OpenRead(temp.Paths.JaNetfilterZipPath);
        AssertZipEntryEqualsFile(archive, "config/xbase64.conf", xbase64ConfPath);
    }

    [Fact]
    public void EnsureInitialized_SkipsXbase64Conf_WhenDomainIsBlank()
    {
        using var temp = new TempExternal();
        CreatePackager(temp, DefaultDomain).EnsureInitialized();
        string xbase64ConfPath = Path.Combine(temp.Paths.JaNetfilterExtractDirectory, "config", "xbase64.conf");
        File.Delete(xbase64ConfPath);

        var logger = new RecordingLogger<JaNetfilterPackager>();
        CertificateService certificates = new(temp.Paths, NullLogger<CertificateService>.Instance);
        JaNetfilterPackager packager = new(temp.Paths, certificates, " ", logger);

        packager.EnsureInitialized();

        Assert.False(File.Exists(xbase64ConfPath));
        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("xbase64", StringComparison.Ordinal));
    }

    [Fact]
    public void PowerConf_ActivationCodeRule_MatchesJavaAlgorithm()
    {
        using var temp = new TempExternal();
        CreatePackager(temp, DefaultDomain).EnsureInitialized();

        string[] lines = ReadPowerConfLines(temp);
        Assert.Equal(5, lines.Length);
        Assert.Equal("[Result]", lines[0]);
        Assert.Equal("; BlueSky Activation Code ", lines[1]);
        Assert.Equal("; BlueSky License Server ", lines[3]);

        RuleOperands rule = ParseRule(lines[2]);
        byte[] codeCaDer = CertTestUtil.ReadCertDer(temp.Paths.CodeCaPath);
        var (_, signature) = ParseCertificate(codeCaDer);
        BigInteger signatureValue = new(signature, isUnsigned: true, isBigEndian: true);
        Assert.Equal(signatureValue.ToString(CultureInfo.InvariantCulture), rule.Signature);
        Assert.Equal(
            ReadCertificateModulus(temp.Paths.CodeRootPath).ToString(CultureInfo.InvariantCulture),
            rule.RootModulus);

        using RSA publicKey = RSA.Create();
        publicKey.ImportFromPem(File.ReadAllText(temp.Paths.PublicKeyPath));
        RSAParameters parameters = publicKey.ExportParameters(includePrivateParameters: false);
        BigInteger modulus = new(parameters.Modulus, isUnsigned: true, isBigEndian: true);
        BigInteger exponent = new(parameters.Exponent, isUnsigned: true, isBigEndian: true);
        Assert.Equal(new BigInteger(65537), exponent);
        Assert.NotEqual(rule.RootModulus, modulus.ToString(CultureInfo.InvariantCulture));

        BigInteger expectedResult = BigInteger.ModPow(signatureValue, exponent, modulus);
        Assert.Equal(expectedResult.ToString(CultureInfo.InvariantCulture), rule.Result);
    }

    [Fact]
    public void PowerConf_ServerRule_MatchesJavaAlgorithm()
    {
        using var temp = new TempExternal();
        CreatePackager(temp, DefaultDomain).EnsureInitialized();

        string[] lines = ReadPowerConfLines(temp);
        Assert.Equal(5, lines.Length);
        RuleOperands rule = ParseRule(lines[4]);

        byte[] serverChildDer = CertTestUtil.ReadCertDer(temp.Paths.ServerChildCaPath);
        var (tbsCertificate, signature) = ParseCertificate(serverChildDer);
        BigInteger signatureValue = new(signature, isUnsigned: true, isBigEndian: true);
        Assert.Equal(signatureValue.ToString(CultureInfo.InvariantCulture), rule.Signature);
        Assert.Equal(
            ReadCertificateModulus(temp.Paths.ServerRootPath).ToString(CultureInfo.InvariantCulture),
            rule.RootModulus);

        byte[] digest = SHA256.HashData(tbsCertificate);
        byte[] expectedAsn1 = [.. Sha256DigestAsn1Prefix, .. digest];
        Assert.Equal(51, expectedAsn1.Length);

        int fillerCount = 512 - expectedAsn1.Length - 3;
        byte[] expectedResultBytes = new byte[1 + fillerCount + 1 + expectedAsn1.Length];
        expectedResultBytes[0] = 0x01;
        Array.Fill(expectedResultBytes, (byte)0xFF, 1, fillerCount);
        expectedResultBytes[1 + fillerCount] = 0x00;
        expectedAsn1.CopyTo(expectedResultBytes, 2 + fillerCount);
        Assert.Equal(511, expectedResultBytes.Length);

        BigInteger expectedResult = new(expectedResultBytes, isUnsigned: true, isBigEndian: true);
        Assert.Equal(expectedResult.ToString(CultureInfo.InvariantCulture), rule.Result);

        BigInteger actualResult = BigInteger.Parse(rule.Result, CultureInfo.InvariantCulture);
        Assert.Equal(expectedResultBytes, actualResult.ToByteArray(isUnsigned: true, isBigEndian: true));
    }

    [Fact]
    public void Xbase64Conf_UsesConfiguredDomain()
    {
        using var temp = new TempExternal();
        CreatePackager(temp, "Test.cc").EnsureInitialized();

        string xbase64ConfPath = Path.Combine(temp.Paths.JaNetfilterExtractDirectory, "config", "xbase64.conf");
        Assert.Equal("[Decoder]\nEQUAL,Test.cc->jrebel.com", File.ReadAllText(xbase64ConfPath));

        using ZipArchive archive = ZipFile.OpenRead(temp.Paths.JaNetfilterZipPath);
        AssertZipEntryEqualsFile(archive, "config/xbase64.conf", xbase64ConfPath);
    }

    private static JaNetfilterPackager CreatePackager(TempExternal temp, string xbase64Domain)
    {
        CertificateService certificates = new(temp.Paths, NullLogger<CertificateService>.Instance);
        return new JaNetfilterPackager(temp.Paths, certificates, xbase64Domain, NullLogger<JaNetfilterPackager>.Instance);
    }

    private static string[] ReadPowerConfLines(TempExternal temp)
    {
        string path = Path.Combine(temp.Paths.JaNetfilterExtractDirectory, "config", "power.conf");
        return File.ReadAllText(path).Split('\n');
    }

    private static RuleOperands ParseRule(string line)
    {
        const string prefix = "EQUAL,";
        Assert.StartsWith(prefix, line);
        string[] sides = line[prefix.Length..].Split("->");
        Assert.Equal(2, sides.Length);
        string[] operands = sides[0].Split(',');
        Assert.Equal(3, operands.Length);
        Assert.Equal(RsaPublicExponentText, operands[1]);
        return new RuleOperands(operands[0], operands[2], sides[1]);
    }

    private static void AssertZipEntryEqualsFile(ZipArchive archive, string entryName, string filePath)
    {
        ZipArchiveEntry? entry = archive.GetEntry(entryName);
        Assert.True(entry is not null, $"Zip entry was not found: {entryName}");
        using Stream stream = entry!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        Assert.Equal(File.ReadAllBytes(filePath), buffer.ToArray());
    }

    private static BigInteger ReadCertificateModulus(string certificatePath)
    {
        using X509Certificate2 certificate = X509Certificate2.CreateFromPem(File.ReadAllText(certificatePath));
        using RSA? key = certificate.GetRSAPublicKey();
        Assert.NotNull(key);
        RSAParameters parameters = key!.ExportParameters(includePrivateParameters: false);
        return new BigInteger(parameters.Modulus, isUnsigned: true, isBigEndian: true);
    }

    private static (byte[] TbsCertificate, byte[] Signature) ParseCertificate(byte[] certificateDer)
    {
        var reader = new AsnReader(certificateDer, AsnEncodingRules.DER);
        AsnReader certificate = reader.ReadSequence();
        byte[] tbsCertificate = certificate.ReadEncodedValue().ToArray();
        certificate.ReadEncodedValue();
        byte[] signature = certificate.ReadBitString(out int unusedBitCount);
        Assert.Equal(0, unusedBitCount);
        certificate.ThrowIfNotEmpty();
        reader.ThrowIfNotEmpty();
        return (tbsCertificate, signature);
    }

    private sealed record RuleOperands(string Signature, string RootModulus, string Result);
}
