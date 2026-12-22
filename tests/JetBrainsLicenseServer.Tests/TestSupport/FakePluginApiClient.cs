using System.Collections.Concurrent;
using JetBrainsLicenseServer.Core.Data;

namespace JetBrainsLicenseServer.Tests.TestSupport;

public sealed class FakePluginApiClient : IPluginApiClient
{
    public Func<int, int, IReadOnlyList<PluginSearchResult>> SearchHandler { get; set; } = (_, _) => [];

    public Func<long, Task<string?>> ProductCodeHandler { get; set; } = _ => Task.FromResult<string?>(null);

    public List<(int Offset, int Max)> SearchCalls { get; } = [];

    public ConcurrentBag<long> ProductCodeCalls { get; } = [];

    public Task<IReadOnlyList<PluginSearchResult>> SearchAsync(int offset, int max, CancellationToken ct)
    {
        SearchCalls.Add((offset, max));
        try
        {
            return Task.FromResult(SearchHandler(offset, max));
        }
        catch (Exception exception)
        {
            return Task.FromException<IReadOnlyList<PluginSearchResult>>(exception);
        }
    }

    public Task<string?> GetProductCodeAsync(long pluginId, CancellationToken ct)
    {
        ProductCodeCalls.Add(pluginId);
        try
        {
            return ProductCodeHandler(pluginId);
        }
        catch (Exception exception)
        {
            return Task.FromException<string?>(exception);
        }
    }
}
