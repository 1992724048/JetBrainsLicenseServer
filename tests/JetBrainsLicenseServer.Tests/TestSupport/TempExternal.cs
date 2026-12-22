using JetBrainsLicenseServer.Core.Storage;

namespace JetBrainsLicenseServer.Tests.TestSupport;

public sealed class TempExternal : IDisposable
{
    private readonly string _tempRoot;

    public TempExternal(bool seed = true)
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "jls-tests", Guid.NewGuid().ToString("N"));
        Paths = new ExternalPaths(Path.Combine(_tempRoot, "external"));
        Directory.CreateDirectory(Paths.Root);

        if (seed)
        {
            SeedBootstrapper.EnsureSeeded(Paths, TestSeedDirectory);
        }
    }

    public static string TestSeedDirectory => Path.Combine(AppContext.BaseDirectory, "TestSeed");

    public ExternalPaths Paths { get; }

    public void Dispose()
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
