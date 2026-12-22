using System.Globalization;
using JetBrainsLicenseServer.Core.Licensing;
using Microsoft.AspNetCore.Mvc;

namespace JetBrainsLicenseServer.Web.Controllers;

internal static class LicenseCodeEndpointHelper
{
    private const string ContentType = "text/plain; charset=UTF-8";

    private const string BadRequestContentType = "text/plain; charset=utf-8";

    private const string ExpiryDateFormat = "yyyy-MM-dd";

    public static IActionResult CreateBadRequest(string message)
    {
        return new ContentResult
        {
            Content = message,
            ContentType = BadRequestContentType,
            StatusCode = StatusCodes.Status400BadRequest,
        };
    }

    public static IActionResult GenerateLicense(
        LicenseCodeService service,
        string? productCode,
        string? licenseName,
        string? assigneeName,
        string? expiryDate,
        string licenseNameField)
    {
        string? validationError = ValidateCommonParameters(
            licenseNameField,
            licenseName,
            assigneeName,
            expiryDate,
            out LicenseParameters parameters);
        if (validationError is not null)
        {
            return CreateBadRequest(validationError);
        }

        string code = service.Generate(
            productCode,
            parameters.LicenseeName,
            parameters.AssigneeName,
            parameters.ExpiryDate);
        return CreateCodeResult(code);
    }

    public static IActionResult GeneratePluginLicense(
        LicenseCodeService service,
        string? pluginId,
        string? licenseeName,
        string? assigneeName,
        string? expiryDate)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return CreateBadRequest(CreateMissingParameterMessage("pluginId"));
        }

        string? validationError = ValidateCommonParameters(
            "licenseeName",
            licenseeName,
            assigneeName,
            expiryDate,
            out LicenseParameters parameters);
        if (validationError is not null)
        {
            return CreateBadRequest(validationError);
        }

        string code = service.GenerateForPlugin(
            pluginId,
            parameters.LicenseeName,
            parameters.AssigneeName,
            parameters.ExpiryDate);
        return CreateCodeResult(code);
    }

    private static string? ValidateCommonParameters(
        string licenseNameField,
        string? licenseName,
        string? assigneeName,
        string? expiryDate,
        out LicenseParameters parameters)
    {
        parameters = default;
        if (string.IsNullOrWhiteSpace(licenseName))
        {
            return CreateMissingParameterMessage(licenseNameField);
        }

        if (string.IsNullOrWhiteSpace(assigneeName))
        {
            return CreateMissingParameterMessage("assigneeName");
        }

        if (string.IsNullOrWhiteSpace(expiryDate))
        {
            return CreateMissingParameterMessage("expiryDate");
        }

        if (!DateOnly.TryParseExact(
            expiryDate,
            ExpiryDateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out DateOnly expiry))
        {
            return $"参数 expiryDate 格式无效，应为 yyyy-MM-dd: {expiryDate}";
        }

        parameters = new LicenseParameters(licenseName, assigneeName, expiry);
        return null;
    }

    private static string CreateMissingParameterMessage(string parameterName)
    {
        return $"缺少必填参数: {parameterName}";
    }

    private static IActionResult CreateCodeResult(string code)
    {
        return new ContentResult
        {
            Content = code,
            ContentType = ContentType,
            StatusCode = StatusCodes.Status200OK,
        };
    }

    private readonly record struct LicenseParameters(string LicenseeName, string AssigneeName, DateOnly ExpiryDate);
}
