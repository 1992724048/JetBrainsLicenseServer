using System.IO.Compression;
using System.Text;
using JetBrainsLicenseServer.Tests.TestSupport;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class XBase64DomainIntegrationTests : IDisposable
{
    private const string StaleXBase64Conf = "[Decoder]\nEQUAL,stale.example->jrebel.com";
    private const string DefaultXBase64Conf = "[Decoder]\nEQUAL,BlueSky.cc->jrebel.com";

    private readonly string _tempRoot;
    private readonly string _seedRoot;

    public XBase64DomainIntegrationTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "jls-tests", Guid.NewGuid().ToString("N"));
        _seedRoot = Path.Combine(_tempRoot, "Seed");
        CopyDirectory(TempExternal.TestSeedDirectory, _seedRoot);
        ReplaceXBase64Conf(Path.Combine(_seedRoot, "agent", "ja-netfilter.zip"), StaleXBase64Conf);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void BlankConfiguredDomain_FallsBackToDefaultBlueSkyCc()
    {
        using var factory = new TestWebAppFactory();
        factory.Settings["Storage:SeedRoot"] = _seedRoot;
        factory.Settings["XBase64:Domain"] = "   ";
        using HttpClient client = factory.CreateClient();

        string xbase64ConfPath = Path.Combine(
            factory.ExternalRoot,
            "agent",
            "ja-netfilter",
            "config",
            "xbase64.conf");
        Assert.Equal(DefaultXBase64Conf, File.ReadAllText(xbase64ConfPath));
    }

    private static void CopyDirectory(string sourceDirectory, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);
        foreach (string sourceFile in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            string relativePath = Path.GetRelativePath(sourceDirectory, sourceFile);
            string targetFile = Path.Combine(targetDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            File.Copy(sourceFile, targetFile);
        }
    }

    private static void ReplaceXBase64Conf(string zipPath, string content)
    {
        using ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Update);
        ZipArchiveEntry entry = archive.GetEntry("config/xbase64.conf")
            ?? throw new InvalidOperationException("Seed archive does not contain config/xbase64.conf.");
        entry.Delete();
        ZipArchiveEntry replacement = archive.CreateEntry("config/xbase64.conf");
        using var writer = new StreamWriter(replacement.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}
