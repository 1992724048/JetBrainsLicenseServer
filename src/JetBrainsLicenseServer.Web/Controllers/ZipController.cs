using JetBrainsLicenseServer.Core.Storage;
using Microsoft.AspNetCore.Mvc;

namespace JetBrainsLicenseServer.Web.Controllers;

public sealed class ZipController : ControllerBase
{
    private const string ArchiveContentType = "application/octet-stream";
    private const string ArchiveDownloadName = "ja-netfilter.zip";

    private readonly ExternalPaths _paths;

    public ZipController(ExternalPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        _paths = paths;
    }

    [HttpGet("ja-netfilter")]
    public IActionResult DownloadJaNetfilter()
    {
        return PhysicalFile(_paths.JaNetfilterZipPath, ArchiveContentType, ArchiveDownloadName);
    }
}
