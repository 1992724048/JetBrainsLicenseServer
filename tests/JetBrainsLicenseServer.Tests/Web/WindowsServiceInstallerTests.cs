using System.Runtime.Versioning;
using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

[SupportedOSPlatform("windows")]
public sealed class WindowsServiceInstallerTests
{
    private const string ExePath = @"C:\APP\JetBrains\JetBrainsLicenseServer.exe";

    [Fact]
    public void BuildCreateArguments_ReturnsScCreateCommandWithQuotedBinPathAndAutoStart()
    {
        string arguments = WindowsServiceInstaller.BuildCreateArguments(ExePath);

        Assert.Equal(
            "create JetBrainsLicenseServer binPath= \"\\\"C:\\APP\\JetBrains\\JetBrainsLicenseServer.exe\\\"\" start= auto DisplayName= \"JetBrains License Server\"",
            arguments);
    }

    [Fact]
    public void BuildDeleteArguments_ReturnsScDeleteCommandForServiceName()
    {
        string arguments = WindowsServiceInstaller.BuildDeleteArguments();

        Assert.Equal("delete JetBrainsLicenseServer", arguments);
    }

    [Fact]
    public void Run_InstallWithoutAdministrator_ReturnsNonZeroExitCodeAndMentionsAdministrator()
    {
        if (WindowsServiceInstaller.IsAdministrator())
        {
            return;
        }

        string output = CaptureOutput(() => WindowsServiceInstaller.Run(new[] { "--install" }), out int exitCode);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("管理员", output);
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
