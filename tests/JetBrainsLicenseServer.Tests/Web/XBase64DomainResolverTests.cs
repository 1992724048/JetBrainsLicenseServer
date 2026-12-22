using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class XBase64DomainResolverTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Resolve_WhenDomainBlank_ReturnsDefaultBlueSkyCc(string? configuredDomain)
    {
        string resolved = XBase64DomainResolver.Resolve(configuredDomain);

        Assert.Equal("BlueSky.cc", resolved);
    }

    [Theory]
    [InlineData("example.com")]
    [InlineData("BlueSky.cc")]
    public void Resolve_WhenDomainConfigured_ReturnsConfiguredDomain(string configuredDomain)
    {
        string resolved = XBase64DomainResolver.Resolve(configuredDomain);

        Assert.Equal(configuredDomain, resolved);
    }
}
