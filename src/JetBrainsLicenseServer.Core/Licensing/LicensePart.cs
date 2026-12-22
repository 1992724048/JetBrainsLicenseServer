namespace JetBrainsLicenseServer.Core.Licensing;

public sealed class LicensePart
{
    public required string LicenseId { get; init; }

    public required string LicenseeName { get; init; }

    public string? AssigneeName { get; init; }

    public required IReadOnlyList<LicenseProduct> Products { get; init; }

    public required string Metadata { get; init; }
}
