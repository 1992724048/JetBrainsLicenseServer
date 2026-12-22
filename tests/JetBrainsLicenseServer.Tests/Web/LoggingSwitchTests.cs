using JetBrainsLicenseServer.Web.Services;
using Microsoft.Extensions.Configuration;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class LoggingSwitchTests
{
    [Fact]
    public void IsLoggingEnabled_WhenEnabledIsTrue_ReturnsTrue()
    {
        IConfiguration configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Logs:Enabled"] = "true",
        });

        Assert.True(LoggingSwitch.IsLoggingEnabled(configuration));
    }

    [Fact]
    public void IsLoggingEnabled_WhenEnabledIsFalse_ReturnsFalse()
    {
        IConfiguration configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Logs:Enabled"] = "false",
        });

        Assert.False(LoggingSwitch.IsLoggingEnabled(configuration));
    }

    [Fact]
    public void IsLoggingEnabled_WhenKeyMissing_ReturnsTrue()
    {
        IConfiguration configuration = BuildConfiguration(new Dictionary<string, string?>());

        Assert.True(LoggingSwitch.IsLoggingEnabled(configuration));
    }

    private static IConfiguration BuildConfiguration(IDictionary<string, string?> values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }
}
