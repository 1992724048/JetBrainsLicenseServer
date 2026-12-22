using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JetBrainsLicenseServer.Tests.TestSupport;

public sealed class TestWebAppFactory : WebApplicationFactory<Program>
{
    private readonly string _tempRoot;

    public TestWebAppFactory()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "jls-tests", Guid.NewGuid().ToString("N"));
        ExternalRoot = Path.Combine(_tempRoot, "external");
    }

    public string ExternalRoot { get; }

    public IDictionary<string, string> Settings { get; } = new Dictionary<string, string>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Storage:ExternalRoot", ExternalRoot);
        builder.UseSetting("Storage:SeedRoot", TempExternal.TestSeedDirectory);
        builder.UseSetting("Plugins:RefreshEnabled", "false");
        builder.UseSetting("Logs:Enabled", "false");
        foreach ((string key, string value) in Settings)
        {
            builder.UseSetting(key, value);
        }
    }

    protected override void Dispose(bool disposing)
    {
        try
        {
            base.Dispose(disposing);
        }
        finally
        {
            DeleteTempRoot();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        finally
        {
            DeleteTempRoot();
        }
    }

    private void DeleteTempRoot()
    {
        // 清理失败不影响测试结果
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
