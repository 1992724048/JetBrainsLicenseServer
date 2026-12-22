using System.Security.Cryptography.X509Certificates;

namespace JetBrainsLicenseServer.Tests.TestSupport;

public static class CertTestUtil
{
    public static byte[] ReadCertDer(string pemPath)
    {
        using X509Certificate2 certificate = X509Certificate2.CreateFromPem(File.ReadAllText(pemPath));
        return certificate.RawData;
    }
}
