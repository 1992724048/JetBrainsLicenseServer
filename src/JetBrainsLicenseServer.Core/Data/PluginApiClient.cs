using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace JetBrainsLicenseServer.Core.Data;

public sealed record PluginSearchResult(long Id, string Name, string PricingModel, string? Icon);

public interface IPluginApiClient
{
    Task<IReadOnlyList<PluginSearchResult>> SearchAsync(int offset, int max, CancellationToken ct);

    Task<string?> GetProductCodeAsync(long pluginId, CancellationToken ct);
}

public sealed class PluginApiClient : IPluginApiClient
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _httpClient;

    public PluginApiClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<PluginSearchResult>> SearchAsync(int offset, int max, CancellationToken ct)
    {
        string requestUri = string.Create(
            CultureInfo.InvariantCulture,
            $"{PluginApiEndpoints.BaseUrl}/api/searchPlugins?max={max}&offset={offset}&orderBy=name");
        using HttpResponseMessage response = await _httpClient.GetAsync(requestUri, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        SearchResponse? payload = await response.Content
            .ReadFromJsonAsync<SearchResponse>(_jsonOptions, ct)
            .ConfigureAwait(false);
        if (payload?.Plugins is null)
        {
            return [];
        }

        List<PluginSearchResult> results = new(payload.Plugins.Count);
        foreach (SearchPlugin plugin in payload.Plugins)
        {
            results.Add(new PluginSearchResult(
                plugin.Id,
                plugin.Name ?? "",
                plugin.PricingModel ?? "",
                plugin.Icon));
        }

        return results;
    }

    public async Task<string?> GetProductCodeAsync(long pluginId, CancellationToken ct)
    {
        string requestUri = string.Create(
            CultureInfo.InvariantCulture,
            $"{PluginApiEndpoints.BaseUrl}/api/plugins/{pluginId}");
        using HttpResponseMessage response = await _httpClient.GetAsync(requestUri, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        PluginDetail? detail = await response.Content
            .ReadFromJsonAsync<PluginDetail>(_jsonOptions, ct)
            .ConfigureAwait(false);

        return detail?.PurchaseInfo?.ProductCode;
    }

    private sealed class SearchResponse
    {
        public List<SearchPlugin>? Plugins { get; set; }
    }

    private sealed class SearchPlugin
    {
        public long Id { get; set; }

        public string? Name { get; set; }

        public string? PricingModel { get; set; }

        public string? Icon { get; set; }
    }

    private sealed class PluginDetail
    {
        public PluginPurchaseInfo? PurchaseInfo { get; set; }
    }

    private sealed class PluginPurchaseInfo
    {
        public string? ProductCode { get; set; }
    }
}

internal static class PluginApiEndpoints
{
    public const string BaseUrl = "https://plugins.jetbrains.com";
}
