using System.Text.Json;
using JetBrainsLicenseServer.Core.Data;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Data;

public sealed class CatalogTests
{
    [Fact]
    public void ProductCatalog_LoadsSeedProducts()
    {
        using var temp = new TempExternal();

        ProductCatalog catalog = new(temp.Paths, NullLogger<ProductCatalog>.Instance);

        Assert.Equal(20, catalog.Products.Count);
        ProductInfo first = catalog.Products[0];
        Assert.Equal("All Jetbrains's Product Or Plugin", first.Name);
        Assert.Equal("", first.ProductCode);
        Assert.Equal("icon-al", first.IconClass);
        ProductInfo intellij = catalog.Products[1];
        Assert.Equal("IntelliJ IDEA", intellij.Name);
        Assert.Equal("II,PCWMP,PSI", intellij.ProductCode);
        Assert.Equal("icon-ii", intellij.IconClass);
    }

    [Fact]
    public void ProductCatalog_GetProductCodes_SplitsCommaSeparatedCodesAndDeduplicates()
    {
        using var temp = new TempExternal();
        ProductCatalog catalog = new(temp.Paths, NullLogger<ProductCatalog>.Instance);

        IReadOnlyList<string> codes = catalog.GetProductCodes();

        Assert.Equal(22, codes.Count);
        Assert.Equal(["II", "PCWMP", "PSI", "PS"], codes.Take(4));
        Assert.Contains("RS0", codes);
        Assert.DoesNotContain("", codes);
        Assert.DoesNotContain("II,PCWMP,PSI", codes);
    }

    [Fact]
    public void ProductCatalog_FiltersNullJsonElements()
    {
        using var temp = new TempExternal(seed: false);
        WriteFile(
            temp.Paths.ProductJsonPath,
            """
            [
              null,
              { "name": "Valid", "productCode": "VAL", "iconClass": "icon-valid" },
              null
            ]
            """);

        ProductCatalog catalog = new(temp.Paths, NullLogger<ProductCatalog>.Instance);

        ProductInfo product = Assert.Single(catalog.Products);
        Assert.Equal("Valid", product.Name);
        Assert.Equal(["VAL"], catalog.GetProductCodes());
    }

    [Fact]
    public void ProductCatalog_MissingFile_ReturnsEmptyListAndLogsWarning()
    {
        using var temp = new TempExternal(seed: false);
        RecordingLogger<ProductCatalog> logger = new();

        ProductCatalog catalog = new(temp.Paths, logger);

        Assert.Empty(catalog.Products);
        Assert.Empty(catalog.GetProductCodes());
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public void ProductCatalog_CorruptJson_ReturnsEmptyListAndLogsWarning()
    {
        using var temp = new TempExternal(seed: false);
        WriteFile(temp.Paths.ProductJsonPath, "{ not an array");
        RecordingLogger<ProductCatalog> logger = new();

        ProductCatalog catalog = new(temp.Paths, logger);

        Assert.Empty(catalog.Products);
        Assert.Empty(catalog.GetProductCodes());
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public void PluginCatalog_LoadsSeedPlugins()
    {
        using var temp = new TempExternal();

        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);

        Assert.Equal(1009, catalog.Plugins.Count);
        PluginInfo first = catalog.Plugins[0];
        Assert.Equal(25828, first.Id);
        Assert.Equal("PLOG", first.ProductCode);
        Assert.Equal(".log", first.Name);
        Assert.Equal("PAID", first.PricingModel);
        Assert.Equal("https://plugins.jetbrains.com/files/25828/694715/icon/default.svg", first.Icon);
    }

    [Fact]
    public void PluginCatalog_ReadsPropertiesCaseInsensitively_AndDeduplicatesProductCodesPreservingOrder()
    {
        using var temp = new TempExternal(seed: false);
        WriteFile(
            temp.Paths.PluginJsonPath,
            """
            [
              { "Id": 1, "ProductCode": "B", "Name": "first", "PricingModel": "PAID", "Icon": "i1" },
              { "Id": 2, "ProductCode": "A", "Name": "second", "PricingModel": "PAID", "Icon": "i2" },
              { "Id": 3, "ProductCode": "B", "Name": "third", "PricingModel": "PAID", "Icon": "i3" },
              { "Id": 4, "ProductCode": "", "Name": "blank", "PricingModel": "FREE", "Icon": "i4" },
              { "Id": 5, "ProductCode": "C", "Name": "fifth", "PricingModel": "PAID", "Icon": "i5" }
            ]
            """);

        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);

        Assert.Equal(5, catalog.Plugins.Count);
        Assert.Equal("B", catalog.Plugins[0].ProductCode);
        Assert.Equal(["B", "A", "C"], catalog.GetProductCodes());
    }

    [Fact]
    public void PluginCatalog_FindProductCode_MatchesExactIdString()
    {
        using var temp = new TempExternal();
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);

        Assert.Equal("PLOG", catalog.FindProductCode("25828"));
        Assert.Equal("PSI", catalog.FindProductCode("14437"));
        Assert.Null(catalog.FindProductCode("025828"));
        Assert.Null(catalog.FindProductCode("999999999"));
        Assert.Null(catalog.FindProductCode("not-a-number"));
    }

    [Fact]
    public void PluginCatalog_FiltersNullJsonElements()
    {
        using var temp = new TempExternal(seed: false);
        WriteFile(
            temp.Paths.PluginJsonPath,
            """
            [
              null,
              { "id": 42, "productCode": "P42", "name": "Valid", "pricingModel": "PAID", "icon": "" },
              null
            ]
            """);

        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);

        PluginInfo plugin = Assert.Single(catalog.Plugins);
        Assert.Equal(42, plugin.Id);
        Assert.Equal("P42", catalog.FindProductCode("42"));
        Assert.Equal(["P42"], catalog.GetProductCodes());
    }

    [Fact]
    public void PluginCatalog_FindProductCode_WithDuplicateIds_ReturnsFirstEntry()
    {
        using var temp = new TempExternal(seed: false);
        WriteFile(
            temp.Paths.PluginJsonPath,
            """
            [
              { "id": 7, "productCode": "FIRST", "name": "First", "pricingModel": "PAID", "icon": "" },
              { "id": 7, "productCode": "SECOND", "name": "Second", "pricingModel": "PAID", "icon": "" }
            ]
            """);

        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);

        Assert.Equal("FIRST", catalog.FindProductCode("7"));
    }

    [Fact]
    public void PluginCatalog_MissingFile_ReturnsEmptyListAndLogsWarning()
    {
        using var temp = new TempExternal(seed: false);
        RecordingLogger<PluginCatalog> logger = new();

        PluginCatalog catalog = new(temp.Paths, logger);

        Assert.Empty(catalog.Plugins);
        Assert.Empty(catalog.GetProductCodes());
        Assert.Null(catalog.FindProductCode("1"));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public void PluginCatalog_CorruptJson_ReturnsEmptyListAndLogsWarning()
    {
        using var temp = new TempExternal(seed: false);
        WriteFile(temp.Paths.PluginJsonPath, "not json");
        RecordingLogger<PluginCatalog> logger = new();

        PluginCatalog catalog = new(temp.Paths, logger);

        Assert.Empty(catalog.Plugins);
        Assert.Empty(catalog.GetProductCodes());
        Assert.Null(catalog.FindProductCode("1"));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public void PluginCatalog_ReplaceAndSave_WritesCamelCaseJsonAndReplacesSnapshot()
    {
        using var temp = new TempExternal();
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        PluginInfo[] updated =
        [
            new PluginInfo
            {
                Id = 9001,
                ProductCode = "PLUGIN_NEW",
                Name = "新插件",
                PricingModel = "PAID",
                Icon = "https://plugins.jetbrains.com/files/9001/icon.svg",
            },
            new PluginInfo
            {
                Id = 9002,
                ProductCode = "PLUGIN_SECOND",
                Name = "Second",
                PricingModel = "FREEMIUM",
                Icon = "icon",
            },
        ];

        catalog.ReplaceAndSave(updated);

        Assert.Equal(updated, catalog.Plugins);
        Assert.Equal("PLUGIN_NEW", catalog.FindProductCode("9001"));
        Assert.Null(catalog.FindProductCode("25828"));
        Assert.Equal(["PLUGIN_NEW", "PLUGIN_SECOND"], catalog.GetProductCodes());

        string rawJson = File.ReadAllText(temp.Paths.PluginJsonPath);
        Assert.Contains("新插件", rawJson);
        using JsonDocument document = JsonDocument.Parse(rawJson);
        JsonElement root = document.RootElement;
        Assert.Equal(JsonValueKind.Array, root.ValueKind);
        Assert.Equal(2, root.GetArrayLength());
        JsonElement firstPlugin = root[0];
        Assert.Equal(
            ["id", "productCode", "name", "pricingModel", "icon"],
            firstPlugin.EnumerateObject().Select(property => property.Name));
        Assert.Equal(9001, firstPlugin.GetProperty("id").GetInt64());
        Assert.Equal("PLUGIN_NEW", firstPlugin.GetProperty("productCode").GetString());
        Assert.Equal("新插件", firstPlugin.GetProperty("name").GetString());
        Assert.Equal("PAID", firstPlugin.GetProperty("pricingModel").GetString());
        Assert.Equal("https://plugins.jetbrains.com/files/9001/icon.svg", firstPlugin.GetProperty("icon").GetString());

        PluginCatalog reloaded = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        Assert.Collection(
            reloaded.Plugins,
            plugin =>
            {
                Assert.Equal(9001, plugin.Id);
                Assert.Equal("PLUGIN_NEW", plugin.ProductCode);
                Assert.Equal("新插件", plugin.Name);
                Assert.Equal("PAID", plugin.PricingModel);
                Assert.Equal("https://plugins.jetbrains.com/files/9001/icon.svg", plugin.Icon);
            },
            plugin =>
            {
                Assert.Equal(9002, plugin.Id);
                Assert.Equal("PLUGIN_SECOND", plugin.ProductCode);
                Assert.Equal("Second", plugin.Name);
                Assert.Equal("FREEMIUM", plugin.PricingModel);
                Assert.Equal("icon", plugin.Icon);
            });
    }

    private static void WriteFile(string path, string content)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, content);
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
