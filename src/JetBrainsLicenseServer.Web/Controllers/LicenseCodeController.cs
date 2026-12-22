using JetBrainsLicenseServer.Core.Licensing;
using Microsoft.AspNetCore.Mvc;

namespace JetBrainsLicenseServer.Web.Controllers;

[Route("license-code")]
public sealed class LicenseCodeController : ControllerBase
{
    private const string InvalidRequestBodyMessage =
        "请求体必须为 JSON 对象，并包含 licenseName、assigneeName、expiryDate";

    private readonly LicenseCodeService _licenseCodes;

    public LicenseCodeController(LicenseCodeService licenseCodes)
    {
        ArgumentNullException.ThrowIfNull(licenseCodes);

        _licenseCodes = licenseCodes;
    }

    [HttpGet("generate")]
    public IActionResult GenerateLicenseByGet(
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

    [HttpPost("generate")]
    public IActionResult GenerateLicenseByPost([FromBody] GenerateLicenseRequest? request)
    {
        if (request is null || !ModelState.IsValid)
        {
            return LicenseCodeEndpointHelper.CreateBadRequest(InvalidRequestBodyMessage);
        }

        return LicenseCodeEndpointHelper.GenerateLicense(
            _licenseCodes,
            request.ProductCode,
            request.LicenseName,
            request.AssigneeName,
            request.ExpiryDate,
            licenseNameField: "licenseName");
    }
}
