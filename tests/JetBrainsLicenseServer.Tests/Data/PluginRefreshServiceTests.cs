using System.Text.Json;
using JetBrainsLicenseServer.Core.Data;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Data;

public sealed class PluginRefreshServiceTests
{
    [Fact]
    public async Task RefreshAsync_MergesNewPaidPluginsWithProductCodes()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            [
                new PluginSearchResult(9001, "New Plugin", "PAID", "/files/9001/icon.svg"),
            ],
            ProductCodeHandler = pluginId => Task.FromResult<string?>(pluginId == 9001 ? "PNEW" : null),
        };
        PluginRefreshService service = CreateService(api, catalog, new RecordingLogger<PluginRefreshService>());

        await service.RefreshAsync(CancellationToken.None);

        Assert.Collection(
            catalog.Plugins,
            plugin => Assert.Equal(100, plugin.Id),
            plugin => Assert.Equal(200, plugin.Id),
            plugin =>
            {
                Assert.Equal(9001, plugin.Id);
                Assert.Equal("PNEW", plugin.ProductCode);
                Assert.Equal("New Plugin", plugin.Name);
                Assert.Equal("PAID", plugin.PricingModel);
                Assert.Equal("https://plugins.jetbrains.com/files/9001/icon.svg", plugin.Icon);
            });
        Assert.Equal([9001L], api.ProductCodeCalls);

        PluginCatalog reloaded = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        Assert.Equal([100L, 200L, 9001L], reloaded.Plugins.Select(plugin => plugin.Id));
        Assert.Equal("PNEW", reloaded.FindProductCode("9001"));
    }

    [Fact]
    public async Task RefreshAsync_ExcludesPluginsAlreadyInCatalog()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            [
                new PluginSearchResult(100, "Old A Updated", "PAID", "/files/100/icon-new.svg"),
                new PluginSearchResult(9001, "New Plugin", "PAID", null),
            ],
            ProductCodeHandler = _ => Task.FromResult<string?>("SHOULD_NOT_FETCH"),
        };
        PluginRefreshService service = CreateService(api, catalog, new RecordingLogger<PluginRefreshService>());

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([9001L], api.ProductCodeCalls);
        Assert.Equal([100L, 200L, 9001L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal("OLD_A", catalog.FindProductCode("100"));
        Assert.Equal("SHOULD_NOT_FETCH", catalog.FindProductCode("9001"));
        Assert.Equal("", catalog.Plugins[2].Icon);
    }

    [Fact]
    public async Task RefreshAsync_ExcludesFreePlugins()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            [
                new PluginSearchResult(9002, "Free Plugin", "FREE", "/files/9002/icon.svg"),
                new PluginSearchResult(9003, "Freemium Plugin", "FREEMIUM", "/files/9003/icon.svg"),
                new PluginSearchResult(9004, "Paid Plugin", "PAID", "/files/9004/icon.svg"),
            ],
            ProductCodeHandler = pluginId => Task.FromResult<string?>($"P{pluginId}"),
        };
        PluginRefreshService service = CreateService(api, catalog, new RecordingLogger<PluginRefreshService>());

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([9003L, 9004L], api.ProductCodeCalls.Order());
        Assert.Equal([100L, 200L, 9003L, 9004L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal("P9003", catalog.FindProductCode("9003"));
        Assert.Equal("P9004", catalog.FindProductCode("9004"));
        Assert.Null(catalog.FindProductCode("9002"));
    }

    [Fact]
    public async Task RefreshAsync_SkipsNewPluginsWithBlankProductCode()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            [
                new PluginSearchResult(9001, "No Purchase Info", "PAID", null),
                new PluginSearchResult(9002, "Blank Code", "PAID", null),
                new PluginSearchResult(9003, "Valid", "PAID", null),
            ],
            ProductCodeHandler = pluginId => Task.FromResult<string?>(pluginId switch
            {
                9001 => null,
                9002 => "   ",
                _ => "POK",
            }),
        };
        PluginRefreshService service = CreateService(api, catalog, logger);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([100L, 200L, 9003L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal("POK", catalog.FindProductCode("9003"));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("9001"));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("9002"));
    }

    [Fact]
    public async Task RefreshAsync_ContinuesPagingWhilePageIsFull_AndStopsOnEmptyPage()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        FakePluginApiClient api = new()
        {
            SearchHandler = (offset, _) => offset switch
            {
                0 =>
                [
                    new PluginSearchResult(9001, "A", "PAID", null),
                    new PluginSearchResult(9002, "B", "PAID", null),
                ],
                _ => [],
            },
            ProductCodeHandler = pluginId => Task.FromResult<string?>($"P{pluginId}"),
        };
        PluginRefreshOptions options = new() { PageSize = 2, ThreadCount = 2 };
        PluginRefreshService service = CreateService(api, catalog, new RecordingLogger<PluginRefreshService>(), options);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([(0, 2), (2, 2)], api.SearchCalls);
        Assert.Equal([100L, 200L, 9001L, 9002L], catalog.Plugins.Select(plugin => plugin.Id));
    }

    [Fact]
    public async Task RefreshAsync_StopsPagingOnShortPage()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        FakePluginApiClient api = new()
        {
            SearchHandler = (offset, _) => offset switch
            {
                0 =>
                [
                    new PluginSearchResult(9001, "A", "PAID", null),
                    new PluginSearchResult(9002, "B", "PAID", null),
                    new PluginSearchResult(9003, "C", "PAID", null),
                ],
                3 => [new PluginSearchResult(9004, "D", "PAID", null)],
                _ => throw new InvalidOperationException("不应请求后续页"),
            },
            ProductCodeHandler = pluginId => Task.FromResult<string?>($"P{pluginId}"),
        };
        PluginRefreshOptions options = new() { PageSize = 3, ThreadCount = 2 };
        PluginRefreshService service = CreateService(api, catalog, new RecordingLogger<PluginRefreshService>(), options);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([(0, 3), (3, 3)], api.SearchCalls);
        Assert.Equal([100L, 200L, 9001L, 9002L, 9003L, 9004L], catalog.Plugins.Select(plugin => plugin.Id));
    }

    [Fact]
    public async Task RefreshAsync_DeduplicatesPluginsByIdAcrossPages()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        FakePluginApiClient api = new()
        {
            SearchHandler = (offset, _) => offset switch
            {
                0 =>
                [
                    new PluginSearchResult(9001, "First", "PAID", null),
                    new PluginSearchResult(9001, "Duplicate", "PAID", null),
                ],
                2 => [new PluginSearchResult(9001, "Third", "PAID", null)],
                _ => [],
            },
            ProductCodeHandler = pluginId => Task.FromResult<string?>($"P{pluginId}"),
        };
        PluginRefreshOptions options = new() { PageSize = 2, ThreadCount = 2 };
        PluginRefreshService service = CreateService(api, catalog, new RecordingLogger<PluginRefreshService>(), options);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([(0, 2), (2, 2)], api.SearchCalls);
        Assert.Equal([9001L], api.ProductCodeCalls);
        Assert.Equal([100L, 200L, 9001L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal("First", catalog.Plugins[2].Name);
    }

    [Fact]
    public async Task RefreshAsync_WhenAllDetailRequestsFail_KeepsOldCacheAndDoesNotThrow()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        string originalJson = File.ReadAllText(temp.Paths.PluginJsonPath);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            [
                new PluginSearchResult(9001, "A", "PAID", null),
                new PluginSearchResult(9002, "B", "PAID", null),
            ],
            ProductCodeHandler = _ => Task.FromException<string?>(new HttpRequestException("network down")),
        };
        PluginRefreshService service = CreateService(api, catalog, logger);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([100L, 200L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal(originalJson, File.ReadAllText(temp.Paths.PluginJsonPath));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("9001"));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("9002"));
    }

    [Fact]
    public async Task RefreshAsync_WhenOneDetailRequestFails_SkipsFailedPluginOnly()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            [
                new PluginSearchResult(9001, "A", "PAID", null),
                new PluginSearchResult(9002, "B", "PAID", null),
            ],
            ProductCodeHandler = pluginId => pluginId == 9001
                ? Task.FromException<string?>(new HttpRequestException("boom"))
                : Task.FromResult<string?>("P9002"),
        };
        PluginRefreshService service = CreateService(api, catalog, logger);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([100L, 200L, 9002L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal("P9002", catalog.FindProductCode("9002"));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("9001"));
    }

    [Fact]
    public async Task RefreshAsync_WhenSearchFails_KeepsOldCacheAndDoesNotThrow()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        string originalJson = File.ReadAllText(temp.Paths.PluginJsonPath);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) => throw new HttpRequestException("offline"),
        };
        PluginRefreshService service = CreateService(api, catalog, logger);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([100L, 200L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal(originalJson, File.ReadAllText(temp.Paths.PluginJsonPath));
        Assert.Empty(api.ProductCodeCalls);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task RefreshAsync_WhenLaterPageFails_KeepsOldCacheAndDoesNotThrow()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        string originalJson = File.ReadAllText(temp.Paths.PluginJsonPath);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (offset, _) => offset == 0
                ?
                [
                    new PluginSearchResult(9001, "A", "PAID", null),
                    new PluginSearchResult(9002, "B", "PAID", null),
                ]
                : throw new HttpRequestException("page failed"),
            ProductCodeHandler = pluginId => Task.FromResult<string?>($"P{pluginId}"),
        };
        PluginRefreshOptions options = new() { PageSize = 2, ThreadCount = 2 };
        PluginRefreshService service = CreateService(api, catalog, logger, options);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([100L, 200L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal(originalJson, File.ReadAllText(temp.Paths.PluginJsonPath));
        Assert.Empty(api.ProductCodeCalls);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task RefreshAsync_WhenRefreshDisabled_SkipsApiAndKeepsCache()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        string originalJson = File.ReadAllText(temp.Paths.PluginJsonPath);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) => throw new InvalidOperationException("不应调用 API"),
        };
        PluginRefreshOptions options = new() { RefreshEnabled = false };
        PluginRefreshService service = CreateService(api, catalog, logger, options);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Empty(api.SearchCalls);
        Assert.Empty(api.ProductCodeCalls);
        Assert.Equal([100L, 200L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal(originalJson, File.ReadAllText(temp.Paths.PluginJsonPath));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Information);
    }

    [Fact]
    public async Task RefreshAsync_WhenNoNewPlugins_DoesNotRewriteCacheFile()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        string originalJson = File.ReadAllText(temp.Paths.PluginJsonPath);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            [
                new PluginSearchResult(100, "Old A", "PAID", null),
                new PluginSearchResult(200, "Old B", "FREEMIUM", null),
            ],
        };
        PluginRefreshService service = CreateService(api, catalog, logger);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Empty(api.ProductCodeCalls);
        Assert.Equal([100L, 200L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal(originalJson, File.ReadAllText(temp.Paths.PluginJsonPath));
    }

    [Fact]
    public async Task RefreshAsync_WhenSearchReturnsNothing_KeepsOldCache()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        string originalJson = File.ReadAllText(temp.Paths.PluginJsonPath);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) => [],
        };
        PluginRefreshService service = CreateService(api, catalog, logger);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal([(0, 20)], api.SearchCalls);
        Assert.Empty(api.ProductCodeCalls);
        Assert.Equal([100L, 200L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Equal(originalJson, File.ReadAllText(temp.Paths.PluginJsonPath));
    }

    [Fact]
    public async Task RefreshAsync_FetchesProductCodesWithBoundedConcurrency()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        int active = 0;
        int maxActive = 0;
        object gate = new();
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) => Enumerable.Range(9001, 8)
                .Select(pluginId => new PluginSearchResult(pluginId, $"Plugin {pluginId}", "PAID", null))
                .ToArray(),
            ProductCodeHandler = async pluginId =>
            {
                int current = Interlocked.Increment(ref active);
                lock (gate)
                {
                    maxActive = Math.Max(maxActive, current);
                }

                await Task.Delay(100);
                Interlocked.Decrement(ref active);
                return $"P{pluginId}";
            },
        };
        PluginRefreshOptions options = new() { PageSize = 10, ThreadCount = 3 };
        PluginRefreshService service = CreateService(api, catalog, new RecordingLogger<PluginRefreshService>(), options);

        await service.RefreshAsync(CancellationToken.None);

        Assert.InRange(maxActive, 2, 3);
        Assert.Equal(8, api.ProductCodeCalls.Count);
        Assert.Equal(10, catalog.Plugins.Count);
    }

    [Fact]
    public async Task RefreshAsync_WhenApiKeepsReturningFullPages_StopsAtPageLimit()
    {
        using var temp = new TempExternal(seed: false);
        WritePluginFile(temp, DefaultExisting);
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        RecordingLogger<PluginRefreshService> logger = new();
        int searchCount = 0;
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            {
                if (Interlocked.Increment(ref searchCount) > 1000)
                {
                    throw new InvalidOperationException("超过分页上限后不应继续请求");
                }

                return [new PluginSearchResult(9001, "New Plugin", "FREE", null)];
            },
        };
        PluginRefreshOptions options = new() { PageSize = 1, ThreadCount = 1 };
        PluginRefreshService service = CreateService(api, catalog, logger, options);

        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal(1000, api.SearchCalls.Count);
        Assert.Equal((0, 1), api.SearchCalls[0]);
        Assert.Equal((999, 1), api.SearchCalls[^1]);
        Assert.Equal([100L, 200L], catalog.Plugins.Select(plugin => plugin.Id));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    private static PluginInfo[] DefaultExisting =>
    [
        new PluginInfo
        {
            Id = 100,
            ProductCode = "OLD_A",
            Name = "Old A",
            PricingModel = "PAID",
            Icon = "https://plugins.jetbrains.com/files/100/icon.svg",
        },
        new PluginInfo
        {
            Id = 200,
            ProductCode = "OLD_B",
            Name = "Old B",
            PricingModel = "FREEMIUM",
            Icon = "https://plugins.jetbrains.com/files/200/icon.svg",
        },
    ];

    private static PluginRefreshService CreateService(
        IPluginApiClient api,
        PluginCatalog catalog,
        ILogger<PluginRefreshService> logger,
        PluginRefreshOptions? options = null)
    {
        return new PluginRefreshService(api, catalog, options ?? new PluginRefreshOptions(), logger);
    }

    private static void WritePluginFile(TempExternal temp, params PluginInfo[] plugins)
    {
        string? directory = Path.GetDirectoryName(temp.Paths.PluginJsonPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(plugins, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        File.WriteAllText(temp.Paths.PluginJsonPath, json);
    }
}
