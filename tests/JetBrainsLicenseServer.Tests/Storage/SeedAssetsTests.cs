using System.Text.Json;
using JetBrainsLicenseServer.Tests.TestSupport;

namespace JetBrainsLicenseServer.Tests.Storage;

public sealed class SeedAssetsTests
{
    private const int ExpectedProductCount = 20;
    private const int ExpectedPluginCount = 1009;

    [Fact]
    public void TestSeedDirectory_ContainsExpectedSeedAssets()
    {
        var seedDirectory = TempExternal.TestSeedDirectory;

        Assert.Equal(ExpectedProductCount, CountJsonArrayItems(Path.Combine(seedDirectory, "data", "product.json")));
        Assert.Equal(ExpectedPluginCount, CountJsonArrayItems(Path.Combine(seedDirectory, "data", "plugin.json")));

        AssertNonEmptyFile(Path.Combine(seedDirectory, "certificate", "code-root.key"));
        AssertNonEmptyFile(Path.Combine(seedDirectory, "certificate", "server-root.key"));
        AssertNonEmptyFile(Path.Combine(seedDirectory, "agent", "ja-netfilter.zip"));
    }

    private static int CountJsonArrayItems(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        return document.RootElement.GetArrayLength();
    }

    private static void AssertNonEmptyFile(string path)
    {
        Assert.True(File.Exists(path), $"Seed file missing: {path}");
        Assert.True(new FileInfo(path).Length > 0, $"Seed file empty: {path}");
    }
}
