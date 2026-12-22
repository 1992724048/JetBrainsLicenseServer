using Microsoft.Extensions.Configuration;

namespace JetBrainsLicenseServer.Web.Services;

public static class LoggingSwitch
{
    private const string EnabledKey = "Logs:Enabled";

    public static bool IsLoggingEnabled(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return configuration.GetValue<bool?>(EnabledKey) ?? true;
    }
}
