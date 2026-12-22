using JetBrainsLicenseServer.Core.Data;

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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.RefreshEnabled)
        {
            _logger.LogInformation("插件刷新功能已禁用，跳过启动刷新");
            return;
        }

        await RefreshSafelyAsync(stoppingToken).ConfigureAwait(false);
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
            _logger.LogError(exception, "插件刷新后台任务执行失败");
        }
    }
}
