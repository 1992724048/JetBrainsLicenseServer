using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace JetBrainsLicenseServer.Web.Services;

[SupportedOSPlatform("windows")]
public static class WindowsServiceInstaller
{
    public const string ServiceName = "JetBrainsLicenseServer";
    public const string DisplayName = "JetBrains License Server";

    private const string InstallArgument = "--install";
    private const string UninstallArgument = "--uninstall";
    private const int ServiceDoesNotExistExitCode = 1060;

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);

        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static string BuildCreateArguments(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);

        return $"create {ServiceName} binPath= \"\\\"{exePath}\\\"\" start= auto DisplayName= \"{DisplayName}\"";
    }

    public static string BuildDeleteArguments()
    {
        return $"delete {ServiceName}";
    }

    public static int Run(string[] args)
    {
        if (HasArgument(args, InstallArgument))
        {
            return Install();
        }

        if (HasArgument(args, UninstallArgument))
        {
            return Uninstall();
        }

        Console.Error.WriteLine($"未知命令。用法：{InstallArgument} 安装服务，{UninstallArgument} 卸载服务。");
        return 1;
    }

    private static bool HasArgument(string[] args, string expected)
    {
        return args.Any(arg => string.Equals(arg, expected, StringComparison.OrdinalIgnoreCase));
    }

    private static int Install()
    {
        if (!EnsureAdministrator())
        {
            return 1;
        }

        ScResult query = RunSc($"query {ServiceName}");
        if (query.ExitCode == 0)
        {
            Console.WriteLine($"服务 {ServiceName} 已存在，无需重复安装。如需启动请执行：sc start {ServiceName}");
            return 0;
        }

        if (query.ExitCode != ServiceDoesNotExistExitCode)
        {
            Console.Error.WriteLine($"查询服务状态失败（退出码 {query.ExitCode}）：{query.Output}");
            return 1;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            Console.Error.WriteLine("无法确定当前程序的可执行文件路径，安装失败。");
            return 1;
        }

        ScResult create = RunSc(BuildCreateArguments(exePath));
        if (create.ExitCode != 0)
        {
            Console.Error.WriteLine($"安装服务失败（退出码 {create.ExitCode}）：{create.Output}");
            return 1;
        }

        Console.WriteLine($"服务 {ServiceName} 安装成功。下一步请执行：sc start {ServiceName}");
        return 0;
    }

    private static int Uninstall()
    {
        if (!EnsureAdministrator())
        {
            return 1;
        }

        ScResult query = RunSc($"query {ServiceName}");
        if (query.ExitCode == ServiceDoesNotExistExitCode)
        {
            Console.WriteLine($"服务 {ServiceName} 未安装，无需卸载。");
            return 0;
        }

        if (query.ExitCode != 0)
        {
            Console.Error.WriteLine($"查询服务状态失败（退出码 {query.ExitCode}）：{query.Output}");
            return 1;
        }

        _ = RunSc($"stop {ServiceName}");

        ScResult delete = RunSc(BuildDeleteArguments());
        if (delete.ExitCode != 0)
        {
            Console.Error.WriteLine($"卸载服务失败（退出码 {delete.ExitCode}）：{delete.Output}");
            return 1;
        }

        Console.WriteLine($"服务 {ServiceName} 已卸载。");
        return 0;
    }

    private static bool EnsureAdministrator()
    {
        if (IsAdministrator())
        {
            return true;
        }

        Console.Error.WriteLine("此操作需要管理员权限，请以管理员身份打开命令提示符或 PowerShell 后重试。");
        return false;
    }

    private static ScResult RunSc(string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "sc.exe",
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 sc.exe。");
        Task<string> standardOutputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> standardErrorTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();

        string output = string.Concat(
            standardOutputTask.GetAwaiter().GetResult(),
            standardErrorTask.GetAwaiter().GetResult()).Trim();
        return new ScResult(process.ExitCode, output);
    }

    private readonly record struct ScResult(int ExitCode, string Output);
}
