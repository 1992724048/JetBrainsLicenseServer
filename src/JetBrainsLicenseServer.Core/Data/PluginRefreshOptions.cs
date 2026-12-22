namespace JetBrainsLicenseServer.Core.Data;

public sealed class PluginRefreshOptions
{
    public bool RefreshEnabled { get; set; } = true;

    public int PageSize { get; set; } = 20;

    public int ThreadCount { get; set; } = 5;

    public int TimeoutMs { get; set; } = 30000;
}
