using JetBrainsLicenseServer.Core.Data;
using JetBrainsLicenseServer.Tests.TestSupport;
using JetBrainsLicenseServer.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class PluginRefreshWorkerTests
{
    [Fact]
    public async Task Worker_RunsRefreshOnceAndCompletes()
    {
        using TempExternal temp = new(seed: false);
        PluginRefreshOptions options = new() { RefreshEnabled = true };
        FakePluginApiClient api = new();
        using PluginRefreshWorker worker = CreateWorker(temp, api, options);

        await worker.StartAsync(CancellationToken.None);
        Task executeTask = worker.ExecuteTask!;
        await executeTask.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        Assert.Single(api.SearchCalls);
        Assert.True(executeTask.IsCompleted);
    }

    [Fact]
    public async Task Worker_Disabled_DoesNotRefresh()
    {
        using TempExternal temp = new(seed: false);
        PluginRefreshOptions options = new() { RefreshEnabled = false };
        FakePluginApiClient api = new();
        using PluginRefreshWorker worker = CreateWorker(temp, api, options);

        await worker.StartAsync(CancellationToken.None);
        Task executeTask = worker.ExecuteTask!;
        await executeTask.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        Assert.Empty(api.SearchCalls);
        Assert.True(executeTask.IsCompleted);
    }

    private static PluginRefreshWorker CreateWorker(
        TempExternal temp,
        FakePluginApiClient api,
        PluginRefreshOptions options)
    {
        PluginCatalog catalog = new(temp.Paths, NullLogger<PluginCatalog>.Instance);
        PluginRefreshService refreshService = new(
            api,
            catalog,
            options,
            NullLogger<PluginRefreshService>.Instance);
        return new PluginRefreshWorker(refreshService, options, NullLogger<PluginRefreshWorker>.Instance);
    }
}
