namespace JetBrainsLicenseServer.Core.Storage;

public sealed class ExternalPaths
{
    public ExternalPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);

        Root = Path.GetFullPath(root);
        ProductJsonPath = Path.Combine(Root, "data", "product.json");
        PluginJsonPath = Path.Combine(Root, "data", "plugin.json");
        CertificateDirectory = Path.Combine(Root, "certificate");
        CodeRootPath = Path.Combine(CertificateDirectory, "code-root.key");
        ServerRootPath = Path.Combine(CertificateDirectory, "server-root.key");
        PrivateKeyPath = Path.Combine(CertificateDirectory, "private.key");
        PublicKeyPath = Path.Combine(CertificateDirectory, "public.key");
        CodeCaPath = Path.Combine(CertificateDirectory, "code-ca.crt");
        ServerCaPath = Path.Combine(CertificateDirectory, "server-ca.crt");
        ServerChildCaPath = Path.Combine(CertificateDirectory, "server-child-ca.crt");
        AgentDirectory = Path.Combine(Root, "agent");
        JaNetfilterZipPath = Path.Combine(AgentDirectory, "ja-netfilter.zip");
        JaNetfilterExtractDirectory = Path.Combine(AgentDirectory, "ja-netfilter");
    }

    public string Root { get; }

    public string ProductJsonPath { get; }

    public string PluginJsonPath { get; }

    public string CertificateDirectory { get; }

    public string CodeRootPath { get; }

    public string ServerRootPath { get; }

    public string PrivateKeyPath { get; }

    public string PublicKeyPath { get; }

    public string CodeCaPath { get; }

    public string ServerCaPath { get; }

    public string ServerChildCaPath { get; }

    public string AgentDirectory { get; }

    public string JaNetfilterZipPath { get; }

    public string JaNetfilterExtractDirectory { get; }
}
