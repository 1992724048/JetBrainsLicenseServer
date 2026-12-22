namespace JetBrainsLicenseServer.Web.Services;

public static class XBase64DomainResolver
{
    public const string DefaultDomain = "BlueSky.cc";

    public static string Resolve(string? configuredDomain)
    {
        return string.IsNullOrWhiteSpace(configuredDomain) ? DefaultDomain : configuredDomain;
    }
}
