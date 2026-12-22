using JetBrainsLicenseServer.Core.Data;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JetBrainsLicenseServer.Web.Services;

public sealed class PluginRefreshWorker : BackgroundService
{
    private readonly PluginRefreshService _refreshService;
    private readonly PluginRefreshOptions _options;
    private readonly ILogger<PluginRefreshWorker> _logger;

    public PluginRefreshWorker(
        PluginRefreshService refreshService,
        PluginRefreshOptions options,
        ILogger<PluginRefreshWorker> logger)
    {
        ArgumentNullException.ThrowIfNull(refreshService);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _refreshService = refreshService;
        _options = options;
        _logger = logger;
    }

    public static DateTimeOffset ComputeNextRun(DateTimeOffset now)
    {
        DateTimeOffset todayNoon = new(now.Year, now.Month, now.Day, 12, 0, 0, now.Offset);
        return now < todayNoon ? todayNoon : todayNoon.AddDays(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.RefreshEnabled)
        {
            _logger.LogInformation("插件刷新功能已禁用，后台刷新服务未启动");
            return;
        }

        await RefreshSafelyAsync(stoppingToken).ConfigureAwait(false);

        while (!stoppingToken.IsCancellationRequested)
        {
            DateTimeOffset now = DateTimeOffset.Now;
            DateTimeOffset nextRun = ComputeNextRun(now);
            _logger.LogInformation("下次插件刷新时间: {NextRun}", nextRun);

            try
            {
                await Task.Delay(nextRun - now, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            await RefreshSafelyAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task RefreshSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await _refreshService.RefreshAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("插件刷新后台服务已停止");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "插件刷新后台任务执行失败，等待下次调度");
        }
    }
}
