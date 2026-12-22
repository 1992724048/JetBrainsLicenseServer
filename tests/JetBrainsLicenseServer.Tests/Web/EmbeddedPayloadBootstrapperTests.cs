using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class EmbeddedPayloadBootstrapperTests : IDisposable
{
    private static readonly (string EntryName, string Content)[] DefaultEntries =
    [
        ("wwwroot/css/app.css", "body { color: red; }"),
        ("wwwroot/js/interop.js", "window.jls = {};"),
        ("JetBrainsLicenseServer.staticwebassets.endpoints.json", "{\"Endpoints\":[]}"),
        ("appsettings.json", "{\"Logs\":{\"Enabled\":true}}"),
        ("Seed/data/product.json", "[{\"name\":\"Rider\"}]"),
    ];

    private readonly string _targetDirectory = Path.Combine(
        Path.GetTempPath(),
        $"jls-bootstrapper-{Guid.NewGuid():N}");

    public EmbeddedPayloadBootstrapperTests()
    {
        Directory.CreateDirectory(_targetDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_targetDirectory))
        {
            Directory.Delete(_targetDirectory, recursive: true);
        }
    }

    [Fact]
    public void EnsureExtracted_NullPayload_NoOp()
    {
        bool extracted = EmbeddedPayloadBootstrapper.EnsureExtracted(null, _targetDirectory);

        Assert.False(extracted);
        Assert.Empty(Directory.GetFileSystemEntries(_targetDirectory));
    }

    [Fact]
    public void EnsureExtracted_ExtractsZipAndWritesStamp()
    {
        byte[] payloadBytes = CreatePayload(DefaultEntries);
        using var payload = new MemoryStream(payloadBytes);

        bool extracted = EmbeddedPayloadBootstrapper.EnsureExtracted(payload, _targetDirectory);

        Assert.True(extracted);
        Assert.Equal("body { color: red; }", File.ReadAllText(Path.Combine(_targetDirectory, "wwwroot", "css", "app.css")));
        Assert.Equal("window.jls = {};", File.ReadAllText(Path.Combine(_targetDirectory, "wwwroot", "js", "interop.js")));
        Assert.Equal(
            "{\"Endpoints\":[]}",
            File.ReadAllText(Path.Combine(_targetDirectory, EmbeddedPayloadBootstrapper.ManifestFileName)));
        Assert.Equal("{\"Logs\":{\"Enabled\":true}}", File.ReadAllText(Path.Combine(_targetDirectory, "appsettings.json")));
        Assert.Equal("[{\"name\":\"Rider\"}]", File.ReadAllText(Path.Combine(_targetDirectory, "Seed", "data", "product.json")));

        string expectedStamp = Convert.ToHexString(SHA256.HashData(payloadBytes));
        Assert.Equal(
            expectedStamp,
            File.ReadAllText(Path.Combine(_targetDirectory, EmbeddedPayloadBootstrapper.StampFileName)));
    }

    [Fact]
    public void EnsureExtracted_SkipsWhenStampMatchesAndManifestExists()
    {
        byte[] payloadBytes = CreatePayload(DefaultEntries);
        Assert.True(EmbeddedPayloadBootstrapper.EnsureExtracted(new MemoryStream(payloadBytes), _targetDirectory));
        string stylePath = Path.Combine(_targetDirectory, "wwwroot", "css", "app.css");
        File.WriteAllText(stylePath, "modified by user");

        bool extractedAgain = EmbeddedPayloadBootstrapper.EnsureExtracted(new MemoryStream(payloadBytes), _targetDirectory);

        Assert.False(extractedAgain);
        Assert.Equal("modified by user", File.ReadAllText(stylePath));
    }

    [Fact]
    public void EnsureExtracted_ReExtractsAndCleansOldWwwroot()
    {
        byte[] payloadBytes = CreatePayload(DefaultEntries);
        Assert.True(EmbeddedPayloadBootstrapper.EnsureExtracted(new MemoryStream(payloadBytes), _targetDirectory));
        string stalePath = Path.Combine(_targetDirectory, "wwwroot", "stale.txt");
        string stylePath = Path.Combine(_targetDirectory, "wwwroot", "css", "app.css");
        string stampPath = Path.Combine(_targetDirectory, EmbeddedPayloadBootstrapper.StampFileName);
        File.WriteAllText(stalePath, "stale");
        File.WriteAllText(stylePath, "outdated");
        File.WriteAllText(stampPath, "STALE");

        bool extractedAgain = EmbeddedPayloadBootstrapper.EnsureExtracted(new MemoryStream(payloadBytes), _targetDirectory);

        Assert.True(extractedAgain);
        Assert.False(File.Exists(stalePath));
        Assert.Equal("body { color: red; }", File.ReadAllText(stylePath));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(payloadBytes)), File.ReadAllText(stampPath));
    }

    [Fact]
    public void EnsureExtracted_DoesNotOverwriteExistingAppSettings()
    {
        const string userSettings = "{\"Kestrel\":{\"Endpoints\":{\"Http\":{\"Url\":\"http://127.0.0.1:9999\"}}}}";
        string appSettingsPath = Path.Combine(_targetDirectory, "appsettings.json");
        File.WriteAllText(appSettingsPath, userSettings);
        byte[] payloadBytes = CreatePayload(DefaultEntries);

        bool extracted = EmbeddedPayloadBootstrapper.EnsureExtracted(new MemoryStream(payloadBytes), _targetDirectory);

        Assert.True(extracted);
        Assert.Equal(userSettings, File.ReadAllText(appSettingsPath));
        Assert.True(File.Exists(Path.Combine(_targetDirectory, "wwwroot", "css", "app.css")));
        Assert.True(File.Exists(Path.Combine(_targetDirectory, EmbeddedPayloadBootstrapper.StampFileName)));
    }

    [Fact]
    public void EnsureExtracted_ReExtractsWhenManifestMissing()
    {
        byte[] payloadBytes = CreatePayload(DefaultEntries);
        Assert.True(EmbeddedPayloadBootstrapper.EnsureExtracted(new MemoryStream(payloadBytes), _targetDirectory));
        string manifestPath = Path.Combine(_targetDirectory, EmbeddedPayloadBootstrapper.ManifestFileName);
        File.Delete(manifestPath);

        bool extractedAgain = EmbeddedPayloadBootstrapper.EnsureExtracted(new MemoryStream(payloadBytes), _targetDirectory);

        Assert.True(extractedAgain);
        Assert.True(File.Exists(manifestPath));
    }

    private static byte[] CreatePayload(IEnumerable<(string EntryName, string Content)> entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string entryName, string content) in entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(entryName);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(content);
            }
        }

        return buffer.ToArray();
    }
}
