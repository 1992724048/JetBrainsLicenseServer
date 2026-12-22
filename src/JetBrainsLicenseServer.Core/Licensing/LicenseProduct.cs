namespace JetBrainsLicenseServer.Core.Licensing;

public sealed class LicenseProduct
{
    public required string Code { get; init; }

    public required string FallbackDate { get; init; }

    public required string PaidUpTo { get; init; }
}
