using JetBrainsLicenseServer.Core.Data;
using JetBrainsLicenseServer.Tests.TestSupport;
using JetBrainsLicenseServer.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class PluginRefreshWorkerTests
{
    private static readonly TimeSpan LocalOffset = TimeSpan.FromHours(8);

    [Fact]
    public void ComputeNextRun_BeforeNoon_ReturnsSameDayNoon()
    {
        DateTimeOffset now = new(2026, 12, 22, 11, 0, 0, LocalOffset);

        DateTimeOffset nextRun = PluginRefreshWorker.ComputeNextRun(now);

        Assert.Equal(new DateTimeOffset(2026, 12, 22, 12, 0, 0, LocalOffset), nextRun);
    }

    [Fact]
    public void ComputeNextRun_AtExactNoon_ReturnsNextDayNoon()
    {
        DateTimeOffset now = new(2026, 12, 22, 12, 0, 0, LocalOffset);

        DateTimeOffset nextRun = PluginRefreshWorker.ComputeNextRun(now);

        Assert.Equal(new DateTimeOffset(2026, 12, 23, 12, 0, 0, LocalOffset), nextRun);
    }

    [Fact]
    public void ComputeNextRun_AfterNoon_ReturnsNextDayNoon()
    {
        DateTimeOffset now = new(2026, 12, 22, 13, 0, 0, LocalOffset);

        DateTimeOffset nextRun = PluginRefreshWorker.ComputeNextRun(now);

        Assert.Equal(new DateTimeOffset(2026, 12, 23, 12, 0, 0, LocalOffset), nextRun);
    }

    [Fact]
    public async Task StartAsync_WhenRefreshDisabled_DoesNotCallApi()
    {
        using TempExternal temp = new(seed: false);
        PluginRefreshOptions options = new() { RefreshEnabled = false };
        FakePluginApiClient api = new();
        using PluginRefreshWorker worker = CreateWorker(temp, api, options);

        await worker.StartAsync(CancellationToken.None);
        await worker.StopAsync(CancellationToken.None);

        Assert.Empty(api.SearchCalls);
    }

    [Fact]
    public async Task StartAsync_WhenRefreshEnabled_RunsStartupRefreshOnce()
    {
        using TempExternal temp = new(seed: false);
        PluginRefreshOptions options = new() { RefreshEnabled = true };
        TaskCompletionSource<bool> refreshStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakePluginApiClient api = new()
        {
            SearchHandler = (_, _) =>
            {
                refreshStarted.TrySetResult(true);
                return [];
            },
        };
        using PluginRefreshWorker worker = CreateWorker(temp, api, options);

        await worker.StartAsync(CancellationToken.None);
        try
        {
            Task completed = await Task.WhenAny(refreshStarted.Task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.Same(refreshStarted.Task, completed);
            Assert.Single(api.SearchCalls);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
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
