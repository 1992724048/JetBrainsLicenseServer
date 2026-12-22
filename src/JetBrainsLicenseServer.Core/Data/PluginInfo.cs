namespace JetBrainsLicenseServer.Core.Data;

public sealed class PluginInfo
{
    public long Id { get; init; }

    public string ProductCode { get; init; } = "";

    public string Name { get; init; } = "";

    public string PricingModel { get; init; } = "";

    public string Icon { get; init; } = "";
}
