using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Certificates;

public sealed class CertificateServiceTests
{
    private const string Sha256WithRsaOid = "1.2.840.113549.1.1.11";

    [Fact]
    public void EnsureCertificates_LeavesRootCertificateFilesUnchanged()
    {
        using var temp = new TempExternal();
        byte[] codeRootSeed = File.ReadAllBytes(
            Path.Combine(TempExternal.TestSeedDirectory, "certificate", "code-root.key"));
        byte[] serverRootSeed = File.ReadAllBytes(
            Path.Combine(TempExternal.TestSeedDirectory, "certificate", "server-root.key"));

        CreateService(temp).EnsureCertificates();

        Assert.Equal(codeRootSeed, File.ReadAllBytes(temp.Paths.CodeRootPath));
        Assert.Equal(serverRootSeed, File.ReadAllBytes(temp.Paths.ServerRootPath));
    }

    [Fact]
    public void EnsureCertificates_WritesPemFilesWithCrlfLineEndings()
    {
        using var temp = new TempExternal();
        CreateService(temp).EnsureCertificates();

        string[] pemPaths =
        [
            temp.Paths.PrivateKeyPath,
            temp.Paths.PublicKeyPath,
            temp.Paths.CodeCaPath,
            temp.Paths.ServerCaPath,
            temp.Paths.ServerChildCaPath,
        ];
        foreach (string pemPath in pemPaths)
        {
            string content = File.ReadAllText(pemPath);
            Assert.Contains("\r\n", content);
            Assert.False(content.Replace("\r\n", "", StringComparison.Ordinal).Contains('\n'));
            Assert.StartsWith("-----BEGIN ", content, StringComparison.Ordinal);
            Assert.Contains("\r\n-----END ", content, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EnsureCertificates_WhenRootCertificateMissing_WritesNoFiles()
    {
        using var temp = new TempExternal();
        File.Delete(temp.Paths.ServerRootPath);
        CertificateService service = CreateService(temp);

        Assert.Throws<FileNotFoundException>(() => service.EnsureCertificates());

        Assert.False(File.Exists(temp.Paths.PrivateKeyPath));
        Assert.False(File.Exists(temp.Paths.PublicKeyPath));
        Assert.False(File.Exists(temp.Paths.CodeCaPath));
        Assert.False(File.Exists(temp.Paths.ServerCaPath));
        Assert.False(File.Exists(temp.Paths.ServerChildCaPath));
    }

    [Fact]
    public void EnsureCertificates_GeneratesAllFiles_WhenMissing()
    {
        using var temp = new TempExternal();
        Assert.False(File.Exists(temp.Paths.PrivateKeyPath));

        CertificateService service = CreateService(temp);
        service.EnsureCertificates();

        Assert.True(File.Exists(temp.Paths.PrivateKeyPath));
        Assert.True(File.Exists(temp.Paths.PublicKeyPath));
        Assert.True(File.Exists(temp.Paths.CodeCaPath));
        Assert.True(File.Exists(temp.Paths.ServerCaPath));
        Assert.True(File.Exists(temp.Paths.ServerChildCaPath));
        Assert.Equal(7, Directory.GetFiles(temp.Paths.CertificateDirectory).Length);
        Assert.StartsWith("-----BEGIN PRIVATE KEY-----", File.ReadAllText(temp.Paths.PrivateKeyPath));
        Assert.StartsWith("-----BEGIN PUBLIC KEY-----", File.ReadAllText(temp.Paths.PublicKeyPath));
    }

    [Fact]
    public void EnsureCertificates_RegeneratesAll_WhenAnyGeneratedFileMissing()
    {
        using var temp = new TempExternal();
        CertificateService service = CreateService(temp);
        service.EnsureCertificates();

        byte[] privateKeyBefore = File.ReadAllBytes(temp.Paths.PrivateKeyPath);
        byte[] publicKeyBefore = File.ReadAllBytes(temp.Paths.PublicKeyPath);
        byte[] codeCaBefore = File.ReadAllBytes(temp.Paths.CodeCaPath);
        byte[] serverCaBefore = File.ReadAllBytes(temp.Paths.ServerCaPath);
        byte[] serverChildBefore = File.ReadAllBytes(temp.Paths.ServerChildCaPath);

        File.Delete(temp.Paths.PublicKeyPath);
        service.EnsureCertificates();

        Assert.True(File.Exists(temp.Paths.PublicKeyPath));
        Assert.NotEqual(privateKeyBefore, File.ReadAllBytes(temp.Paths.PrivateKeyPath));
        Assert.NotEqual(publicKeyBefore, File.ReadAllBytes(temp.Paths.PublicKeyPath));
        Assert.NotEqual(codeCaBefore, File.ReadAllBytes(temp.Paths.CodeCaPath));
        Assert.NotEqual(serverCaBefore, File.ReadAllBytes(temp.Paths.ServerCaPath));
        Assert.NotEqual(serverChildBefore, File.ReadAllBytes(temp.Paths.ServerChildCaPath));
        Assert.Equal(7, Directory.GetFiles(temp.Paths.CertificateDirectory).Length);
    }

    [Fact]
    public void EnsureCertificates_LeavesFilesUntouched_WhenAllPresent()
    {
        using var temp = new TempExternal();
        CertificateService service = CreateService(temp);
        service.EnsureCertificates();

        byte[] privateKeyBefore = File.ReadAllBytes(temp.Paths.PrivateKeyPath);
        byte[] publicKeyBefore = File.ReadAllBytes(temp.Paths.PublicKeyPath);
        byte[] codeCaBefore = File.ReadAllBytes(temp.Paths.CodeCaPath);
        byte[] serverCaBefore = File.ReadAllBytes(temp.Paths.ServerCaPath);
        byte[] serverChildBefore = File.ReadAllBytes(temp.Paths.ServerChildCaPath);

        service.EnsureCertificates();

        Assert.Equal(privateKeyBefore, File.ReadAllBytes(temp.Paths.PrivateKeyPath));
        Assert.Equal(publicKeyBefore, File.ReadAllBytes(temp.Paths.PublicKeyPath));
        Assert.Equal(codeCaBefore, File.ReadAllBytes(temp.Paths.CodeCaPath));
        Assert.Equal(serverCaBefore, File.ReadAllBytes(temp.Paths.ServerCaPath));
        Assert.Equal(serverChildBefore, File.ReadAllBytes(temp.Paths.ServerChildCaPath));
    }

    [Fact]
    public void EnsureCertificates_IsSafeUnderConcurrentCalls()
    {
        using var temp = new TempExternal();
        CertificateService service = CreateService(temp);

        Parallel.For(0, 4, _ => service.EnsureCertificates());

        Assert.Equal(7, Directory.GetFiles(temp.Paths.CertificateDirectory).Length);
        using CertificateSnapshot snapshot = service.GetSnapshot();
        using X509Certificate2 serverChild = LoadPemCertificate(temp.Paths.ServerChildCaPath);
        using RSA? serverChildPublicKey = serverChild.GetRSAPublicKey();
        Assert.NotNull(serverChildPublicKey);

        byte[] payload = Encoding.UTF8.GetBytes("concurrent-certificate-generation");
        byte[] signature = snapshot.PrivateKey.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Assert.True(serverChildPublicKey!.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void GeneratedCertificates_HaveJavaCompatibleIdentity()
    {
        using var temp = new TempExternal();
        CertificateService service = CreateService(temp);
        service.EnsureCertificates();

        using X509Certificate2 codeCa = LoadPemCertificate(temp.Paths.CodeCaPath);
        using X509Certificate2 serverCa = LoadPemCertificate(temp.Paths.ServerCaPath);
        using X509Certificate2 serverChild = LoadPemCertificate(temp.Paths.ServerChildCaPath);

        Assert.Equal("CN=JetProfile CA", codeCa.Issuer);
        Assert.Equal("CN=License Servers CA", serverCa.Issuer);
        Assert.Equal("CN=License Servers CA", serverChild.Issuer);
        Assert.Equal("CN=BlueSky-Jetbrains-Help", codeCa.Subject);
        Assert.Equal("CN=BlueSky-Jetbrains-Help", serverCa.Subject);
        Assert.Equal("CN=bluesky.lsrv.jetbrains.com", serverChild.Subject);

        Assert.Equal(Sha256WithRsaOid, codeCa.SignatureAlgorithm.Value);
        Assert.Equal(Sha256WithRsaOid, serverCa.SignatureAlgorithm.Value);
        Assert.Equal(Sha256WithRsaOid, serverChild.SignatureAlgorithm.Value);
        Assert.True(VerifyCertificateSignature(codeCa));
        Assert.True(VerifyCertificateSignature(serverCa));
        Assert.True(VerifyCertificateSignature(serverChild));

        TimeSpan validity = serverChild.NotAfter - serverChild.NotBefore;
        Assert.InRange(validity.TotalDays, 36524, 36527);

        DateTime notBeforeUtc = serverChild.NotBefore.ToUniversalTime();
        DateTime notAfterUtc = serverChild.NotAfter.ToUniversalTime();
        DateTime yesterdayUtc = DateTime.UtcNow.AddDays(-1);
        Assert.InRange(notBeforeUtc, yesterdayUtc.AddMinutes(-10), yesterdayUtc.AddMinutes(10));
        DateTime expectedNotAfterUtc = DateTime.UtcNow.AddYears(100);
        Assert.InRange(notAfterUtc, expectedNotAfterUtc.AddMinutes(-10), expectedNotAfterUtc.AddMinutes(10));

        DateTime expectedNotAfterFromNotBefore = notBeforeUtc.AddDays(1).AddYears(100);
        Assert.InRange(
            notAfterUtc,
            expectedNotAfterFromNotBefore.AddSeconds(-1),
            expectedNotAfterFromNotBefore.AddSeconds(1));

        long nowMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long serial = Convert.ToInt64(serverChild.GetSerialNumberString(), 16);
        Assert.InRange(serial, nowMilliseconds - 300_000, nowMilliseconds + 300_000);

        X509Extension ekuExtension = GetExtension(serverChild, "2.5.29.37");
        Assert.False(ekuExtension.Critical);
        var ekuReader = new AsnReader(ekuExtension.RawData, AsnEncodingRules.DER);
        AsnReader ekuSequence = ekuReader.ReadSequence();
        var purposes = new List<string>();
        while (ekuSequence.HasData)
        {
            purposes.Add(ekuSequence.ReadObjectIdentifier());
        }

        Assert.Equal(["1.3.6.1.5.5.7.3.1", "1.3.6.1.5.5.7.3.2"], purposes);
        ekuReader.ThrowIfNotEmpty();

        X509Extension keyUsageExtension = GetExtension(serverChild, "2.5.29.15");
        Assert.True(keyUsageExtension.Critical);
        var keyUsageReader = new AsnReader(keyUsageExtension.RawData, AsnEncodingRules.DER);
        byte[] keyUsageBits = keyUsageReader.ReadBitString(out int unusedBitCount);
        Assert.Equal((byte)0xA8, keyUsageBits[0]);
        Assert.Equal(3, unusedBitCount);
        keyUsageReader.ThrowIfNotEmpty();

        X509Extension skiExtension = GetExtension(serverChild, "2.5.29.14");
        Assert.False(skiExtension.Critical);
        var skiReader = new AsnReader(skiExtension.RawData, AsnEncodingRules.DER);
        byte[] subjectKeyIdentifier = skiReader.ReadOctetString();
        Assert.Equal(20, subjectKeyIdentifier.Length);
        using (RSA? serverChildPublicKey = serverChild.GetRSAPublicKey())
        {
            Assert.NotNull(serverChildPublicKey);
            Assert.Equal(SHA1.HashData(serverChildPublicKey!.ExportRSAPublicKey()), subjectKeyIdentifier);
        }

        X509Extension akiExtension = GetExtension(serverChild, "2.5.29.35");
        Assert.False(akiExtension.Critical);
        var akiReader = new AsnReader(akiExtension.RawData, AsnEncodingRules.DER);
        AsnReader akiSequence = akiReader.ReadSequence();
        byte[] authorityKeyIdentifier = akiSequence.ReadOctetString(
            new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: false));
        Assert.Equal(20, authorityKeyIdentifier.Length);
        using (X509Certificate2 serverRoot = LoadPemCertificate(temp.Paths.ServerRootPath))
        using (RSA? serverRootPublicKey = serverRoot.GetRSAPublicKey())
        {
            Assert.NotNull(serverRootPublicKey);
            Assert.Equal(SHA1.HashData(serverRootPublicKey!.ExportRSAPublicKey()), authorityKeyIdentifier);
        }

        using CertificateSnapshot snapshot = service.GetSnapshot();
        Assert.Equal(4096, snapshot.PrivateKey.KeySize);
        Assert.Equal(codeCa.RawData, snapshot.CodeCaDer);
        Assert.Equal(serverCa.RawData, snapshot.ServerCaDer);
        Assert.Equal(serverChild.RawData, snapshot.ServerChildCaDer);

        byte[] payload = Encoding.UTF8.GetBytes("certificate-pairing-check");
        byte[] signature = snapshot.PrivateKey.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using RSA publicKey = RSA.Create();
        publicKey.ImportFromPem(File.ReadAllText(temp.Paths.PublicKeyPath));
        Assert.True(publicKey.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void ServerChildCertificate_SanIsRawSubjectString()
    {
        using var temp = new TempExternal();
        CertificateService service = CreateService(temp);
        service.EnsureCertificates();

        using X509Certificate2 serverChild = LoadPemCertificate(temp.Paths.ServerChildCaPath);
        X509Extension sanExtension = GetExtension(serverChild, "2.5.29.17");
        Assert.False(sanExtension.Critical);

        var reader = new AsnReader(sanExtension.RawData, AsnEncodingRules.DER);
        AsnReader sanSequence = reader.ReadSequence();
        Asn1Tag dnsNameTag = new(TagClass.ContextSpecific, 2, isConstructed: false);
        Assert.Equal(dnsNameTag, sanSequence.PeekTag());
        string dnsName = sanSequence.ReadCharacterString(UniversalTagNumber.IA5String, dnsNameTag);
        Assert.Equal("CN=bluesky.lsrv.jetbrains.com", dnsName);
        Assert.False(sanSequence.HasData);
        reader.ThrowIfNotEmpty();
    }

    private static CertificateService CreateService(TempExternal temp)
    {
        return new CertificateService(temp.Paths, NullLogger<CertificateService>.Instance);
    }

    private static X509Certificate2 LoadPemCertificate(string path)
    {
        return X509Certificate2.CreateFromPem(File.ReadAllText(path));
    }

    private static X509Extension GetExtension(X509Certificate2 certificate, string oid)
    {
        X509Extension? extension = certificate.Extensions[oid];
        Assert.True(extension is not null, $"Certificate extension {oid} was not found.");
        return extension!;
    }

    private static bool VerifyCertificateSignature(X509Certificate2 certificate)
    {
        var reader = new AsnReader(certificate.RawData, AsnEncodingRules.DER);
        AsnReader certificateSequence = reader.ReadSequence();
        byte[] tbsCertificate = certificateSequence.ReadEncodedValue().ToArray();
        certificateSequence.ReadEncodedValue();
        byte[] signature = certificateSequence.ReadBitString(out int unusedBitCount);
        Assert.Equal(0, unusedBitCount);

        using RSA? publicKey = certificate.GetRSAPublicKey();
        Assert.NotNull(publicKey);
        return publicKey!.VerifyData(
            tbsCertificate,
            signature,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
    }
}
