using JetBrainsLicenseServer.Core.Data;
using JetBrainsLicenseServer.Core.Licensing;
using Microsoft.AspNetCore.Mvc;

namespace JetBrainsLicenseServer.Web.Controllers;

[Route("api")]
public sealed class DataController : ControllerBase
{
    private const string JaNetfilterPath = "/ja-netfilter";

    private readonly LicenseCodeService _licenseCodes;
    private readonly ProductCatalog _products;
    private readonly PluginCatalog _plugins;

    public DataController(LicenseCodeService licenseCodes, ProductCatalog products, PluginCatalog plugins)
    {
        ArgumentNullException.ThrowIfNull(licenseCodes);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(plugins);

        _licenseCodes = licenseCodes;
        _products = products;
        _plugins = plugins;
    }

    [HttpGet("products")]
    public IActionResult GetProducts()
    {
        return Ok(_products.Products);
    }

    [HttpGet("plugins")]
    public IActionResult GetPlugins()
    {
        return Ok(_plugins.Plugins);
    }

    [HttpGet("generateLicense")]
    public IActionResult GenerateLicense(
        [FromQuery] string? productCode,
        [FromQuery] string? licenseeName,
        [FromQuery] string? assigneeName,
        [FromQuery] string? expiryDate)
    {
        return LicenseCodeEndpointHelper.GenerateLicense(
            _licenseCodes,
            productCode,
            licenseeName,
            assigneeName,
            expiryDate,
            licenseNameField: "licenseeName");
    }

    [HttpGet("generatePluginLicense")]
    public IActionResult GeneratePluginLicense(
        [FromQuery] string? pluginId,
        [FromQuery] string? licenseeName,
        [FromQuery] string? assigneeName,
        [FromQuery] string? expiryDate)
    {
        return LicenseCodeEndpointHelper.GeneratePluginLicense(
            _licenseCodes,
            pluginId,
            licenseeName,
            assigneeName,
            expiryDate);
    }

    [HttpGet("downloadAgent")]
    public IActionResult DownloadAgent()
    {
        return Redirect(JaNetfilterPath);
    }
}
