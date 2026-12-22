using Microsoft.JSInterop;

namespace JetBrainsLicenseServer.Web.Services;

public sealed record UserConfig(string LicenseName, string AssigneeName)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(LicenseName) && !string.IsNullOrWhiteSpace(AssigneeName);
}

public sealed class UserPreferences
{
    private const string LicenseNameKey = "licenseName";
    private const string AssigneeNameKey = "assigneeName";

    private readonly IJSRuntime _jsRuntime;

    public UserPreferences(IJSRuntime jsRuntime)
    {
        ArgumentNullException.ThrowIfNull(jsRuntime);

        _jsRuntime = jsRuntime;
    }

    public async Task<UserConfig> GetAsync()
    {
        var licenseName = await _jsRuntime.InvokeAsync<string?>("jls.getPref", LicenseNameKey);
        var assigneeName = await _jsRuntime.InvokeAsync<string?>("jls.getPref", AssigneeNameKey);

        return new UserConfig(licenseName ?? string.Empty, assigneeName ?? string.Empty);
    }

    public async Task SaveAsync(string licenseName, string assigneeName)
    {
        ArgumentNullException.ThrowIfNull(licenseName);
        ArgumentNullException.ThrowIfNull(assigneeName);

        var values = new Dictionary<string, string>
        {
            [LicenseNameKey] = licenseName,
            [AssigneeNameKey] = assigneeName
        };
        var saved = await _jsRuntime.InvokeAsync<bool>("jls.setPrefs", values);
        if (!saved)
        {
            throw new InvalidOperationException("浏览器本地存储不可用，无法保存配置。");
        }
    }
}
