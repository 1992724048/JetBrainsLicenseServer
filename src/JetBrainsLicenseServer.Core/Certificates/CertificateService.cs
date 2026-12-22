using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using JetBrainsLicenseServer.Core.Storage;
using Microsoft.Extensions.Logging;

namespace JetBrainsLicenseServer.Core.Certificates;

public sealed class CertificateService
{
    private const int RsaKeySizeBits = 4096;
    private const int ValidityYears = 100;
    private const string CodeCaIssuerCommonName = "JetProfile CA";
    private const string LicenseServersCaIssuerCommonName = "License Servers CA";
    private const string ApplicationSubjectCommonName = "BlueSky-Jetbrains-Help";
    private const string LicenseServerSubjectCommonName = "bluesky.lsrv.jetbrains.com";

    private static readonly Lock _certificateLock = new();

    private readonly ExternalPaths _paths;
    private readonly ILogger<CertificateService> _logger;

    public CertificateService(ExternalPaths paths, ILogger<CertificateService> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(logger);

        _paths = paths;
        _logger = logger;
    }

    public void EnsureCertificates()
    {
        lock (_certificateLock)
        {
            if (AllGeneratedFilesExist())
            {
                _logger.LogDebug("证书文件已存在，跳过生成");
                return;
            }

            _logger.LogInformation("检测到证书文件缺失，开始生成证书");
            GenerateCertificates();
            _logger.LogInformation("证书生成完成");
        }
    }

    public CertificateSnapshot GetSnapshot()
    {
        lock (_certificateLock)
        {
            RSA privateKey = RSA.Create();
            try
            {
                privateKey.ImportFromPem(File.ReadAllText(_paths.PrivateKeyPath));
                return new CertificateSnapshot
                {
                    PrivateKey = privateKey,
                    CodeCaDer = ReadCertificateDer(_paths.CodeCaPath),
                    ServerCaDer = ReadCertificateDer(_paths.ServerCaPath),
                    ServerChildCaDer = ReadCertificateDer(_paths.ServerChildCaPath),
                };
            }
            catch
            {
                privateKey.Dispose();
                throw;
            }
        }
    }

    private bool AllGeneratedFilesExist()
    {
        return File.Exists(_paths.PrivateKeyPath)
            && File.Exists(_paths.PublicKeyPath)
            && File.Exists(_paths.CodeCaPath)
            && File.Exists(_paths.ServerCaPath)
            && File.Exists(_paths.ServerChildCaPath);
    }

    private void GenerateCertificates()
    {
        byte[] authorityKeyIdentifier = ReadAuthorityKeyIdentifier();

        using RSA key = RSA.Create(RsaKeySizeBits);
        byte[] subjectKeyIdentifier = CertificateBuilder.ComputeKeyIdentifier(key);

        DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        DateTimeOffset notBefore = now.AddDays(-1);
        DateTimeOffset notAfter = now.AddYears(ValidityYears);

        byte[] codeCaCertificate = CertificateBuilder.Build(
            CodeCaIssuerCommonName,
            ApplicationSubjectCommonName,
            key,
            notBefore,
            notAfter,
            CurrentSerialNumber());
        byte[] serverCaCertificate = CertificateBuilder.Build(
            LicenseServersCaIssuerCommonName,
            ApplicationSubjectCommonName,
            key,
            notBefore,
            notAfter,
            CurrentSerialNumber());
        X509Extension[] serverChildExtensions = CertificateBuilder.CreateServerChildExtensions(
            authorityKeyIdentifier,
            subjectKeyIdentifier,
            LicenseServerSubjectCommonName);
        byte[] serverChildCertificate = CertificateBuilder.Build(
            LicenseServersCaIssuerCommonName,
            LicenseServerSubjectCommonName,
            key,
            notBefore,
            notAfter,
            CurrentSerialNumber(),
            serverChildExtensions);

        string privateKeyPem = NormalizePemLineEndings(key.ExportPkcs8PrivateKeyPem());
        string publicKeyPem = NormalizePemLineEndings(key.ExportSubjectPublicKeyInfoPem());
        string codeCaPem = EncodeCertificatePem(codeCaCertificate);
        string serverCaPem = EncodeCertificatePem(serverCaCertificate);
        string serverChildPem = EncodeCertificatePem(serverChildCertificate);

        Directory.CreateDirectory(_paths.CertificateDirectory);
        File.WriteAllText(_paths.PrivateKeyPath, privateKeyPem);
        File.WriteAllText(_paths.PublicKeyPath, publicKeyPem);
        File.WriteAllText(_paths.CodeCaPath, codeCaPem);
        File.WriteAllText(_paths.ServerCaPath, serverCaPem);
        File.WriteAllText(_paths.ServerChildCaPath, serverChildPem);
    }

    private byte[] ReadAuthorityKeyIdentifier()
    {
        using X509Certificate2 serverRootCertificate = X509Certificate2.CreateFromPem(
            File.ReadAllText(_paths.ServerRootPath));
        using RSA? serverRootKey = serverRootCertificate.GetRSAPublicKey();
        if (serverRootKey is null)
        {
            throw new InvalidOperationException(
                $"Server root certificate does not contain an RSA public key: {_paths.ServerRootPath}");
        }

        return CertificateBuilder.ComputeKeyIdentifier(serverRootKey);
    }

    private static long CurrentSerialNumber()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    private static string EncodeCertificatePem(byte[] derBytes)
    {
        return NormalizePemLineEndings(PemEncoding.WriteString("CERTIFICATE", derBytes));
    }

    private static string NormalizePemLineEndings(string pem)
    {
        return pem.ReplaceLineEndings("\r\n");
    }

    private static byte[] ReadCertificateDer(string path)
    {
        using X509Certificate2 certificate = X509Certificate2.CreateFromPem(File.ReadAllText(path));
        return certificate.RawData;
    }
}
