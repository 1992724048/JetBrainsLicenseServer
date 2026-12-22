namespace JetBrainsLicenseServer.Web.Controllers;

public sealed class GenerateLicenseRequest
{
    public string? LicenseName { get; init; }

    public string? AssigneeName { get; init; }

    public string? ExpiryDate { get; init; }

    public string? ProductCode { get; init; }
}
