using JetBrainsLicenseServer.Core.Agent;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Core.Data;
using JetBrainsLicenseServer.Core.Licensing;
using JetBrainsLicenseServer.Core.Storage;
using JetBrainsLicenseServer.Web.Components;
using JetBrainsLicenseServer.Web.Services;
using Serilog;

const string ServiceName = "JetBrainsLicenseServer";
const string XBase64DomainVariableName = "XBASE64_DOMAIN";

if (args.Any(arg => string.Equals(arg, WindowsServiceInstaller.InstallArgument, StringComparison.OrdinalIgnoreCase)
    || string.Equals(arg, WindowsServiceInstaller.UninstallArgument, StringComparison.OrdinalIgnoreCase)))
{
    if (!OperatingSystem.IsWindows())
    {
        Console.Error.WriteLine("Windows 服务命令仅支持在 Windows 上运行。");
        return 1;
    }

    return WindowsServiceInstaller.Run(args);
}

try
{
    using Stream? payload = typeof(Program).Assembly.GetManifestResourceStream(EmbeddedPayloadBootstrapper.PayloadResourceName);
    EmbeddedPayloadBootstrapper.EnsureExtracted(payload, AppContext.BaseDirectory);
}
catch (Exception exception)
{
    Console.Error.WriteLine($"内嵌资源解压失败: {exception.Message}");
    return 1;
}

var webApplicationOptions = new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
};
var builder = WebApplication.CreateBuilder(webApplicationOptions);

builder.Services.AddWindowsService(serviceOptions => serviceOptions.ServiceName = ServiceName);
if (LoggingSwitch.IsLoggingEnabled(builder.Configuration))
{
    builder.Services.AddSerilog(loggerConfiguration => loggerConfiguration
        .WriteTo.Console()
        .WriteTo.File(
            Path.Combine(AppContext.BaseDirectory, "logs", "JetBrainsLicenseServer-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 30));
}
else
{
    builder.Logging.ClearProviders();
}

var xbase64DomainOverride = Environment.GetEnvironmentVariable(XBase64DomainVariableName);
if (!string.IsNullOrWhiteSpace(xbase64DomainOverride))
{
    builder.Configuration["XBase64:Domain"] = xbase64DomainOverride;
}

var xbase64Domain = XBase64DomainResolver.Resolve(builder.Configuration["XBase64:Domain"]);

var paths = new ExternalPaths(StoragePathResolver.ResolveExternalRoot(
    builder.Configuration["Storage:ExternalRoot"],
    AppContext.BaseDirectory));
var seedRoot = StoragePathResolver.ResolveSeedRoot(
    builder.Configuration["Storage:SeedRoot"],
    AppContext.BaseDirectory);
var pluginRefreshOptions = builder.Configuration.GetSection("Plugins").Get<PluginRefreshOptions>()
    ?? new PluginRefreshOptions();

builder.Services.AddSingleton(paths);
builder.Services.AddSingleton<ProductCatalog>();
builder.Services.AddSingleton<PluginCatalog>();
builder.Services.AddSingleton<CertificateService>();
builder.Services.AddSingleton<LicenseCodeGenerator>();
builder.Services.AddSingleton<LicenseCodeService>();
builder.Services.AddSingleton(pluginRefreshOptions);
builder.Services.AddHttpClient<IPluginApiClient, PluginApiClient>((serviceProvider, client) =>
{
    var refreshOptions = serviceProvider.GetRequiredService<PluginRefreshOptions>();
    client.Timeout = TimeSpan.FromMilliseconds(Math.Max(1, refreshOptions.TimeoutMs));
});
builder.Services.AddSingleton<PluginRefreshService>();
builder.Services.AddHostedService<PluginRefreshWorker>();
builder.Services.AddSingleton(serviceProvider => new JaNetfilterPackager(
    serviceProvider.GetRequiredService<ExternalPaths>(),
    serviceProvider.GetRequiredService<CertificateService>(),
    xbase64Domain,
    serviceProvider.GetRequiredService<ILogger<JaNetfilterPackager>>()));
builder.Services.AddScoped<UserPreferences>();

builder.Services.AddControllers();
builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy => policy
    .AllowAnyOrigin()
    .AllowAnyMethod()
    .AllowAnyHeader()));
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

SeedBootstrapper.EnsureSeeded(paths, seedRoot);
app.Services.GetRequiredService<CertificateService>().EnsureCertificates();
app.Services.GetRequiredService<JaNetfilterPackager>().EnsureInitialized();

app.UseCors();
app.UseAntiforgery();

app.MapControllers();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

return 0;

public partial class Program;
