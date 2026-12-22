using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace JetBrainsLicenseServer.Web.Services;

public static class WindowsServiceInstaller
{
    public const string ServiceName = "JetBrainsLicenseServer";
    public const string DisplayName = "JetBrains License Server";
    public const string InstallArgument = "--install";
    public const string UninstallArgument = "--uninstall";

    private const string ScExecutableFileName = "sc.exe";
    private const string DotNetHostName = "dotnet";
    private const string DotNetHostFileName = "dotnet.exe";
    private const int ServiceDoesNotExistExitCode = 1060;
    private const int FailureExitCode = -1;
    private const int ProcessTerminationWaitMilliseconds = 5000;

    private static readonly TimeSpan _scTimeout = TimeSpan.FromSeconds(30);

    public enum ServiceCommand
    {
        Unknown,
        Install,
        Uninstall,
    }

    [SupportedOSPlatform("windows")]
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

    [SupportedOSPlatform("windows")]
    public static int Run(string[] args)
    {
        return Run(args, IsAdministrator);
    }

    public static string? ResolveExePath()
    {
        return ResolveExePath(Environment.ProcessPath, GetEntryAssemblyLocation());
    }

    internal static ServiceCommand ParseCommand(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (HasArgument(args, InstallArgument))
        {
            return ServiceCommand.Install;
        }

        if (HasArgument(args, UninstallArgument))
        {
            return ServiceCommand.Uninstall;
        }

        return ServiceCommand.Unknown;
    }

    internal static int Run(string[] args, Func<bool> isAdministrator)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(isAdministrator);

        ServiceCommand command = ParseCommand(args);
        if (command == ServiceCommand.Install)
        {
            return Install(isAdministrator);
        }

        if (command == ServiceCommand.Uninstall)
        {
            return Uninstall(isAdministrator);
        }

        Console.Error.WriteLine($"未知命令。用法：{InstallArgument} 安装服务，{UninstallArgument} 卸载服务。");
        return 1;
    }

    internal static string? ResolveExePath(string? processPath, string? entryAssemblyLocation)
    {
        if (string.IsNullOrWhiteSpace(processPath))
        {
            return null;
        }

        if (!IsDotNetHost(processPath))
        {
            return processPath;
        }

        return string.IsNullOrWhiteSpace(entryAssemblyLocation) ? null : entryAssemblyLocation;
    }

    [UnconditionalSuppressMessage("SingleFile", "IL3000",
        Justification = "仅 dotnet 宿主托管 dll 时使用入口程序集路径；单文件发布下 ProcessPath 为 exe，不进入该回退")]
    private static string? GetEntryAssemblyLocation()
    {
        return Assembly.GetEntryAssembly()?.Location;
    }

    private static bool IsDotNetHost(string processPath)
    {
        string fileName = Path.GetFileName(processPath);
        return string.Equals(fileName, DotNetHostName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, DotNetHostFileName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasArgument(string[] args, string expected)
    {
        return args.Any(arg => string.Equals(arg, expected, StringComparison.OrdinalIgnoreCase));
    }

    private static int Install(Func<bool> isAdministrator)
    {
        if (!EnsureAdministrator(isAdministrator))
        {
            return 1;
        }

        if (!TryRunSc("查询服务状态", $"query {ServiceName}", out ScResult query))
        {
            return 1;
        }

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

        string? exePath = ResolveExePath();
        if (string.IsNullOrWhiteSpace(exePath))
        {
            Console.Error.WriteLine("无法确定当前程序的可执行文件路径，安装失败。");
            return 1;
        }

        if (!TryRunSc("安装服务", BuildCreateArguments(exePath), out ScResult create))
        {
            return 1;
        }

        if (create.ExitCode != 0)
        {
            Console.Error.WriteLine($"安装服务失败（退出码 {create.ExitCode}）：{create.Output}");
            return 1;
        }

        Console.WriteLine($"服务 {ServiceName} 安装成功。下一步请执行：sc start {ServiceName}");
        return 0;
    }

    private static int Uninstall(Func<bool> isAdministrator)
    {
        if (!EnsureAdministrator(isAdministrator))
        {
            return 1;
        }

        if (!TryRunSc("查询服务状态", $"query {ServiceName}", out ScResult query))
        {
            return 1;
        }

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

        if (!TryRunSc("卸载服务", BuildDeleteArguments(), out ScResult delete))
        {
            return 1;
        }

        if (delete.ExitCode != 0)
        {
            Console.Error.WriteLine($"卸载服务失败（退出码 {delete.ExitCode}）：{delete.Output}");
            return 1;
        }

        Console.WriteLine($"服务 {ServiceName} 已卸载。");
        return 0;
    }

    private static bool EnsureAdministrator(Func<bool> isAdministrator)
    {
        if (isAdministrator())
        {
            return true;
        }

        Console.Error.WriteLine("此操作需要管理员权限，请以管理员身份打开命令提示符或 PowerShell 后重试。");
        return false;
    }

    private static bool TryRunSc(string action, string arguments, out ScResult result)
    {
        result = RunSc(arguments);
        if (result.Error is null)
        {
            return true;
        }

        Console.Error.WriteLine($"{action}失败：{result.Error}");
        return false;
    }

    private static ScResult RunSc(string arguments)
    {
        return RunSc(arguments, ScExecutableFileName, _scTimeout);
    }

    internal static ScResult RunSc(string arguments, string executableFileName, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentException.ThrowIfNullOrWhiteSpace(executableFileName);
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "超时时间必须大于零。");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executableFileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        try
        {
            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return ScResult.Failure($"无法启动 {executableFileName}。");
            }

            Task<string> standardOutputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> standardErrorTask = process.StandardError.ReadToEndAsync();
            int timeoutMilliseconds = (int)Math.Min(int.MaxValue, Math.Ceiling(timeout.TotalMilliseconds));
            if (!process.WaitForExit(timeoutMilliseconds))
            {
                bool terminated = TerminateProcess(process);
                ObserveReadTasks(standardOutputTask, standardErrorTask, terminated);
                string terminationNote = terminated
                    ? "已终止子进程。"
                    : "终止子进程失败，请手动结束该进程。";
                return ScResult.Failure(string.Create(
                    CultureInfo.InvariantCulture,
                    $"执行 {executableFileName} 超时（{timeout.TotalSeconds:0.###} 秒），{terminationNote}"));
            }

            string output = string.Concat(
                standardOutputTask.GetAwaiter().GetResult(),
                standardErrorTask.GetAwaiter().GetResult()).Trim();
            return new ScResult(process.ExitCode, output);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return ScResult.Failure($"无法执行 {executableFileName}：{exception.Message}");
        }
    }

    private static void ObserveReadTasks(Task<string> standardOutputTask, Task<string> standardErrorTask, bool waitForCompletion)
    {
        Task reads = Task.WhenAll(standardOutputTask, standardErrorTask);
        if (waitForCompletion)
        {
            try
            {
                if (reads.Wait(ProcessTerminationWaitMilliseconds))
                {
                    return;
                }
            }
            catch (AggregateException)
            {
                // 子进程终止后管道关闭导致的读取异常，已在此处观察到
                return;
            }
        }

        _ = reads.ContinueWith(
            static task =>
            {
                _ = task.Exception;
            },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static bool TerminateProcess(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            return process.WaitForExit(ProcessTerminationWaitMilliseconds);
        }
        catch (InvalidOperationException)
        {
            // 进程已退出
            return true;
        }
        catch (Win32Exception)
        {
            // 终止失败由调用方提示
            return false;
        }
    }

    internal readonly record struct ScResult(int ExitCode, string Output, string? Error = null)
    {
        public static ScResult Failure(string error)
        {
            return new ScResult(FailureExitCode, string.Empty, error);
        }
    }
}
