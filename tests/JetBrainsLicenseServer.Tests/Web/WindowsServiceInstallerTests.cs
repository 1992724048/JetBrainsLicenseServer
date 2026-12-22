using System.Diagnostics;
using System.Runtime.Versioning;
using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

[SupportedOSPlatform("windows")]
public sealed class WindowsServiceInstallerTests
{
    private const string ExePath = @"C:\APP\JetBrains\JetBrainsLicenseServer.exe";
    private const string EntryAssemblyLocation = @"C:\APP\JetBrains\JetBrainsLicenseServer.dll";

    [Fact]
    public void CommandLineArguments_UseExpectedLiterals()
    {
        Assert.Equal("--install", WindowsServiceInstaller.InstallArgument);
        Assert.Equal("--uninstall", WindowsServiceInstaller.UninstallArgument);
    }

    [Fact]
    public void BuildCreateArguments_ReturnsScCreateCommandWithQuotedBinPathAndAutoStart()
    {
        string arguments = WindowsServiceInstaller.BuildCreateArguments(ExePath);

        Assert.Equal(
            "create JetBrainsLicenseServer binPath= \"\\\"C:\\APP\\JetBrains\\JetBrainsLicenseServer.exe\\\"\" start= auto DisplayName= \"JetBrains License Server\"",
            arguments);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildCreateArguments_WhenExePathBlank_ThrowsArgumentException(string? exePath)
    {
        Assert.ThrowsAny<ArgumentException>(() => WindowsServiceInstaller.BuildCreateArguments(exePath!));
    }

    [Fact]
    public void BuildDeleteArguments_ReturnsScDeleteCommandForServiceName()
    {
        string arguments = WindowsServiceInstaller.BuildDeleteArguments();

        Assert.Equal("delete JetBrainsLicenseServer", arguments);
    }

    [Theory]
    [InlineData("--install", WindowsServiceInstaller.ServiceCommand.Install)]
    [InlineData("--INSTALL", WindowsServiceInstaller.ServiceCommand.Install)]
    [InlineData("--Install", WindowsServiceInstaller.ServiceCommand.Install)]
    [InlineData("--uninstall", WindowsServiceInstaller.ServiceCommand.Uninstall)]
    [InlineData("--UNINSTALL", WindowsServiceInstaller.ServiceCommand.Uninstall)]
    [InlineData("--help", WindowsServiceInstaller.ServiceCommand.Unknown)]
    [InlineData("", WindowsServiceInstaller.ServiceCommand.Unknown)]
    public void ParseCommand_MatchesArgumentCaseInsensitively(
        string argument,
        WindowsServiceInstaller.ServiceCommand expected)
    {
        WindowsServiceInstaller.ServiceCommand command = WindowsServiceInstaller.ParseCommand(new[] { argument });

        Assert.Equal(expected, command);
    }

    [Fact]
    public void ParseCommand_WhenNoArguments_ReturnsUnknown()
    {
        WindowsServiceInstaller.ServiceCommand command = WindowsServiceInstaller.ParseCommand(Array.Empty<string>());

        Assert.Equal(WindowsServiceInstaller.ServiceCommand.Unknown, command);
    }

    [Fact]
    public void ParseCommand_WhenInstallAndUninstallGiven_PrefersInstall()
    {
        WindowsServiceInstaller.ServiceCommand installFirst = WindowsServiceInstaller.ParseCommand(
            new[] { "--install", "--uninstall" });
        WindowsServiceInstaller.ServiceCommand uninstallFirst = WindowsServiceInstaller.ParseCommand(
            new[] { "--uninstall", "--install" });

        Assert.Equal(WindowsServiceInstaller.ServiceCommand.Install, installFirst);
        Assert.Equal(WindowsServiceInstaller.ServiceCommand.Install, uninstallFirst);
    }

    [Theory]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe", EntryAssemblyLocation, EntryAssemblyLocation)]
    [InlineData(@"C:\Program Files\dotnet\dotnet.EXE", EntryAssemblyLocation, EntryAssemblyLocation)]
    [InlineData("dotnet", EntryAssemblyLocation, EntryAssemblyLocation)]
    [InlineData(ExePath, EntryAssemblyLocation, ExePath)]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe", null, null)]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe", "   ", null)]
    [InlineData(null, EntryAssemblyLocation, null)]
    [InlineData("   ", EntryAssemblyLocation, null)]
    public void ResolveExePath_ReturnsExecutablePathOrFallsBackForDotNetHost(
        string? processPath,
        string? entryAssemblyLocation,
        string? expected)
    {
        string? resolved = WindowsServiceInstaller.ResolveExePath(processPath, entryAssemblyLocation);

        Assert.Equal(expected, resolved);
    }

    [Fact]
    public void Run_UnknownCommand_WritesUsageAndReturnsNonZero()
    {
        string output = CaptureOutput(
            () => WindowsServiceInstaller.Run(new[] { "--help" }, () => false),
            out int exitCode);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("未知命令", output, StringComparison.Ordinal);
        Assert.Contains("--install", output, StringComparison.Ordinal);
        Assert.Contains("--uninstall", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--install")]
    [InlineData("--INSTALL")]
    [InlineData("--uninstall")]
    [InlineData("--UNINSTALL")]
    public void Run_WhenNotAdministrator_ReturnsNonZeroAndMentionsAdministrator(string argument)
    {
        string output = CaptureOutput(
            () => WindowsServiceInstaller.Run(new[] { argument }, () => false),
            out int exitCode);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("管理员", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RunSc_WhenProcessSucceeds_ReturnsExitCodeAndStandardOutput()
    {
        var result = WindowsServiceInstaller.RunSc("/c echo hello", "cmd.exe", TimeSpan.FromSeconds(10));

        Assert.Equal(0, result.ExitCode);
        Assert.Null(result.Error);
        Assert.Equal("hello", result.Output);
    }

    [Fact]
    public void RunSc_WhenExecutableMissing_ReturnsFriendlyFailure()
    {
        var result = WindowsServiceInstaller.RunSc(
            "query JetBrainsLicenseServer",
            "jls-missing-sc.exe",
            TimeSpan.FromSeconds(5));

        Assert.Equal(-1, result.ExitCode);
        Assert.NotNull(result.Error);
        Assert.Contains("无法执行 jls-missing-sc.exe", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunSc_WhenProcessExceedsTimeout_TerminatesProcessAndReturnsFailure()
    {
        string markerPath = Path.Combine(Path.GetTempPath(), $"jls-sc-timeout-{Guid.NewGuid():N}.txt");
        string preferredPowerShellPath = Path.Combine(
            Environment.SystemDirectory,
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");
        string powershellPath = File.Exists(preferredPowerShellPath) ? preferredPowerShellPath : "powershell.exe";
        string script =
            $"Start-Sleep -Milliseconds 600; Set-Content -LiteralPath '{markerPath}' -Value alive";
        try
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            var result = WindowsServiceInstaller.RunSc(
                $"-NoProfile -NonInteractive -Command \"{script}\"",
                powershellPath,
                TimeSpan.FromMilliseconds(150));
            stopwatch.Stop();

            Assert.Equal(-1, result.ExitCode);
            Assert.NotNull(result.Error);
            Assert.Contains("超时", result.Error, StringComparison.Ordinal);
            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(10),
                $"RunSc 超时返回耗时过长: {stopwatch.Elapsed}");

            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.False(File.Exists(markerPath), "超时后子进程仍继续执行并写出了标记文件。");
        }
        finally
        {
            if (File.Exists(markerPath))
            {
                File.Delete(markerPath);
            }
        }
    }

    private static string CaptureOutput(Func<int> action, out int exitCode)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);
            Console.SetError(writer);
            exitCode = action();
            return writer.ToString();
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }
}
