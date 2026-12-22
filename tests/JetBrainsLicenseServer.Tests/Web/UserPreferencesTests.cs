using JetBrainsLicenseServer.Tests.TestSupport;
using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class UserPreferencesTests
{
    [Theory]
    [InlineData("BlueSky", "张三", true)]
    [InlineData("BlueSky", "   ", false)]
    [InlineData("   ", "张三", false)]
    [InlineData("", "张三", false)]
    [InlineData("BlueSky", "", false)]
    [InlineData("", "", false)]
    public void UserConfig_IsConfigured_RequiresBothNamesNonBlank(string licenseName, string assigneeName, bool expected)
    {
        var config = new UserConfig(licenseName, assigneeName);

        Assert.Equal(expected, config.IsConfigured);
    }

    [Fact]
    public void UserConfig_IsConfigured_TreatsNullNamesAsNotConfigured()
    {
        Assert.False(new UserConfig(null!, "张三").IsConfigured);
        Assert.False(new UserConfig("BlueSky", null!).IsConfigured);
        Assert.False(new UserConfig(null!, null!).IsConfigured);
    }

    [Fact]
    public async Task GetAsync_ReturnsValuesFromExpectedLocalStorageKeys()
    {
        var runtime = new StubJsRuntime
        {
            Handler = (identifier, args) =>
            {
                Assert.Equal("jls.getPref", identifier);
                string key = Assert.IsType<string>(args[0]);
                return key switch
                {
                    "licenseName" => "BlueSky",
                    "assigneeName" => "张三",
                    _ => null
                };
            }
        };
        var preferences = new UserPreferences(runtime);

        UserConfig config = await preferences.GetAsync();

        Assert.Equal("BlueSky", config.LicenseName);
        Assert.Equal("张三", config.AssigneeName);
        Assert.True(config.IsConfigured);
        Assert.Equal(new[] { "licenseName", "assigneeName" }, runtime.Calls.Select(call => (string)call.Args[0]!));
    }

    [Fact]
    public async Task GetAsync_WhenKeysMissing_ReturnsEmptyNames()
    {
        var runtime = new StubJsRuntime();
        var preferences = new UserPreferences(runtime);

        UserConfig config = await preferences.GetAsync();

        Assert.Equal(string.Empty, config.LicenseName);
        Assert.Equal(string.Empty, config.AssigneeName);
        Assert.False(config.IsConfigured);
    }

    [Fact]
    public async Task SaveAsync_WritesBothKeysInSingleAtomicInteropCall()
    {
        var runtime = new StubJsRuntime { Handler = (_, _) => true };
        var preferences = new UserPreferences(runtime);

        await preferences.SaveAsync("BlueSky", "张三");

        (string identifier, object?[] args) = Assert.Single(runtime.Calls);
        Assert.Equal("jls.setPrefs", identifier);
        var values = Assert.IsType<Dictionary<string, string>>(Assert.Single(args));
        Assert.Equal(2, values.Count);
        Assert.Equal("BlueSky", values["licenseName"]);
        Assert.Equal("张三", values["assigneeName"]);
    }

    [Fact]
    public async Task SaveAsync_WhenAtomicWriteFails_ThrowsInvalidOperationException()
    {
        var runtime = new StubJsRuntime { Handler = (_, _) => false };
        var preferences = new UserPreferences(runtime);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => preferences.SaveAsync("BlueSky", "张三"));

        Assert.Contains("本地存储不可用", exception.Message, StringComparison.Ordinal);
        Assert.Single(runtime.Calls);
    }

    [Fact]
    public async Task SaveAsync_RejectsNullArguments()
    {
        var preferences = new UserPreferences(new StubJsRuntime());

        await Assert.ThrowsAsync<ArgumentNullException>(() => preferences.SaveAsync(null!, "张三"));
        await Assert.ThrowsAsync<ArgumentNullException>(() => preferences.SaveAsync("BlueSky", null!));
    }
}
