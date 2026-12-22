using Microsoft.Extensions.Logging;

namespace JetBrainsLicenseServer.Core.Data;

public sealed class PluginRefreshService
{
    internal const int MaxSearchPages = 1000;

    private readonly IPluginApiClient _api;
    private readonly PluginCatalog _catalog;
    private readonly PluginRefreshOptions _options;
    private readonly ILogger<PluginRefreshService> _logger;

    public PluginRefreshService(
        IPluginApiClient api,
        PluginCatalog catalog,
        PluginRefreshOptions options,
        ILogger<PluginRefreshService> logger)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _api = api;
        _catalog = catalog;
        _options = options;
        _logger = logger;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (!_options.RefreshEnabled)
        {
            _logger.LogInformation("插件刷新功能已禁用，跳过刷新任务");
            return;
        }

        int pageSize = Math.Max(1, _options.PageSize);
        int threadCount = Math.Max(1, _options.ThreadCount);

        try
        {
            IReadOnlyList<PluginSearchResult> fetched = await FetchAllPluginsAsync(pageSize, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<PluginInfo> existing = _catalog.Plugins;
            List<PluginSearchResult> candidates = FilterNewPlugins(fetched, existing);
            _logger.LogInformation(
                "插件过滤完成，原始数量: {FetchedCount}, 缓存数量: {ExistingCount}, 过滤后数量: {CandidateCount}",
                fetched.Count,
                existing.Count,
                candidates.Count);

            List<PluginInfo> newPlugins = candidates.Count == 0
                ? []
                : await FetchPluginInfosAsync(candidates, threadCount, cancellationToken).ConfigureAwait(false);
            List<PluginInfo> merged = Merge(existing, newPlugins);
            if (newPlugins.Count == 0)
            {
                _logger.LogInformation("没有新的插件需要保存");
                return;
            }

            _catalog.ReplaceAndSave(merged);
            _logger.LogInformation(
                "插件缓存已更新，原有数量: {ExistingCount}, 新增数量: {NewCount}, 当前总数: {TotalCount}",
                existing.Count,
                newPlugins.Count,
                merged.Count);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "插件刷新失败，保留旧缓存");
        }
    }

    private async Task<List<PluginSearchResult>> FetchAllPluginsAsync(int pageSize, CancellationToken cancellationToken)
    {
        List<PluginSearchResult> allPlugins = [];
        int offset = 0;
        int fetchedPages = 0;
        while (true)
        {
            IReadOnlyList<PluginSearchResult> page = await _api
                .SearchAsync(offset, pageSize, cancellationToken)
                .ConfigureAwait(false);
            fetchedPages++;
            if (page.Count == 0)
            {
                break;
            }

            allPlugins.AddRange(page);
            if (page.Count < pageSize)
            {
                break;
            }

            if (fetchedPages >= MaxSearchPages)
            {
                _logger.LogWarning("插件列表分页达到上限 {MaxPages} 页，停止继续翻页", MaxSearchPages);
                break;
            }

            offset += pageSize;
        }

        return allPlugins;
    }

    private static List<PluginSearchResult> FilterNewPlugins(
        IReadOnlyList<PluginSearchResult> fetched,
        IReadOnlyList<PluginInfo> existing)
    {
        HashSet<long> existingIds = new(existing.Count);
        foreach (PluginInfo plugin in existing)
        {
            existingIds.Add(plugin.Id);
        }

        List<PluginSearchResult> candidates = [];
        HashSet<long> candidateIds = [];
        foreach (PluginSearchResult plugin in fetched)
        {
            if (string.Equals(plugin.PricingModel, "FREE", StringComparison.Ordinal))
            {
                continue;
            }

            if (existingIds.Contains(plugin.Id) || !candidateIds.Add(plugin.Id))
            {
                continue;
            }

            candidates.Add(plugin);
        }

        return candidates;
    }

    private async Task<List<PluginInfo>> FetchPluginInfosAsync(
        IReadOnlyList<PluginSearchResult> candidates,
        int threadCount,
        CancellationToken cancellationToken)
    {
        PluginInfo?[] fetched = new PluginInfo?[candidates.Count];
        ParallelOptions parallelOptions = new()
        {
            MaxDegreeOfParallelism = threadCount,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(
            Enumerable.Range(0, candidates.Count),
            parallelOptions,
            async (index, token) =>
            {
                fetched[index] = await FetchPluginInfoAsync(candidates[index], token).ConfigureAwait(false);
            }).ConfigureAwait(false);

        List<PluginInfo> plugins = new(candidates.Count);
        foreach (PluginInfo? plugin in fetched)
        {
            if (plugin is not null)
            {
                plugins.Add(plugin);
            }
        }

        return plugins;
    }

    private async Task<PluginInfo?> FetchPluginInfoAsync(PluginSearchResult plugin, CancellationToken cancellationToken)
    {
        try
        {
            string? productCode = await _api.GetProductCodeAsync(plugin.Id, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(productCode))
            {
                _logger.LogWarning("插件产品代码为空，跳过插件: {Name} (ID: {Id})", plugin.Name, plugin.Id);
                return null;
            }

            return new PluginInfo
            {
                Id = plugin.Id,
                ProductCode = productCode,
                Name = plugin.Name,
                PricingModel = plugin.PricingModel,
                Icon = BuildIconUrl(plugin.Icon),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "获取插件详情失败，跳过插件: {Name} (ID: {Id})", plugin.Name, plugin.Id);
            return null;
        }
    }

    private static string BuildIconUrl(string? iconPath)
    {
        if (string.IsNullOrWhiteSpace(iconPath))
        {
            return "";
        }

        bool isAbsolute = iconPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || iconPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        return isAbsolute ? iconPath : PluginApiEndpoints.BaseUrl + iconPath;
    }

    private static List<PluginInfo> Merge(IReadOnlyList<PluginInfo> existing, IReadOnlyList<PluginInfo> newPlugins)
    {
        List<PluginInfo> merged = new(existing.Count + newPlugins.Count);
        HashSet<long> seenIds = new(existing.Count);
        foreach (PluginInfo plugin in existing)
        {
            if (seenIds.Add(plugin.Id))
            {
                merged.Add(plugin);
            }
        }

        foreach (PluginInfo plugin in newPlugins)
        {
            if (seenIds.Add(plugin.Id))
            {
                merged.Add(plugin);
            }
        }

        return merged;
    }
}
