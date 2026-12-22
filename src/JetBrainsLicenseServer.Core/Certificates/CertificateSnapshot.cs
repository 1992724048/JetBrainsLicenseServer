using System.Security.Cryptography;

namespace JetBrainsLicenseServer.Core.Certificates;

public sealed class CertificateSnapshot : IDisposable
{
    public required RSA PrivateKey { get; init; }

    public required byte[] CodeCaDer { get; init; }

    public required byte[] ServerCaDer { get; init; }

    public required byte[] ServerChildCaDer { get; init; }

    public void Dispose()
    {
        PrivateKey.Dispose();
    }
}
