using JetBrainsLicenseServer.Core.Data;

namespace JetBrainsLicenseServer.Core.Licensing;

public sealed class LicenseCodeService
{
    private const string PluginCodePrefix = "PLUGIN_";

    private readonly LicenseCodeGenerator _generator;
    private readonly ProductCatalog _products;
    private readonly PluginCatalog _plugins;

    public LicenseCodeService(LicenseCodeGenerator generator, ProductCatalog products, PluginCatalog plugins)
    {
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(plugins);

        _generator = generator;
        _products = products;
        _plugins = plugins;
    }

    public string Generate(string? productCode, string licenseeName, string assigneeName, DateOnly expiryDate)
    {
        ArgumentNullException.ThrowIfNull(licenseeName);
        ArgumentNullException.ThrowIfNull(assigneeName);

        IReadOnlyList<string> productCodes = string.IsNullOrWhiteSpace(productCode)
            ? CollectAllProductCodes()
            : SplitProductCodes(productCode);

        return _generator.Generate(productCodes, licenseeName, assigneeName, expiryDate);
    }

    public string GenerateForPlugin(string pluginId, string licenseeName, string assigneeName, DateOnly expiryDate)
    {
        ArgumentNullException.ThrowIfNull(pluginId);
        ArgumentNullException.ThrowIfNull(licenseeName);
        ArgumentNullException.ThrowIfNull(assigneeName);

        string? productCode = _plugins.FindProductCode(pluginId);
        if (string.IsNullOrWhiteSpace(productCode))
        {
            productCode = PluginCodePrefix + pluginId;
        }

        return _generator.Generate([productCode], licenseeName, assigneeName, expiryDate);
    }

    private List<string> CollectAllProductCodes()
    {
        List<string> codes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        AddDistinctCodes(_products.GetProductCodes(), codes, seen);
        AddDistinctCodes(_plugins.GetProductCodes(), codes, seen);
        return codes;
    }

    private static void AddDistinctCodes(IReadOnlyList<string> source, List<string> destination, HashSet<string> seen)
    {
        foreach (string code in source)
        {
            if (seen.Add(code))
            {
                destination.Add(code);
            }
        }
    }

    private static List<string> SplitProductCodes(string productCode)
    {
        List<string> codes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (string part in productCode.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (seen.Add(part))
            {
                codes.Add(part);
            }
        }

        return codes;
    }
}
