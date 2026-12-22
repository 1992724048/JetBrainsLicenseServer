using JetBrainsLicenseServer.Core.Storage;

namespace JetBrainsLicenseServer.Tests.Storage;

public sealed class SeedBootstrapperTests
{
    private static readonly string[] SeedRelativePaths =
    [
        Path.Combine("data", "product.json"),
        Path.Combine("data", "plugin.json"),
        Path.Combine("certificate", "code-root.key"),
        Path.Combine("certificate", "server-root.key"),
        Path.Combine("agent", "ja-netfilter.zip"),
    ];

    [Fact]
    public void EnsureSeeded_CopiesMissingFiles_AndCreatesDirectories()
    {
        var temp = CreateTempDirectory();
        try
        {
            var seed = Path.Combine(temp, "seed");
            WriteSeedFile(seed, Path.Combine("data", "product.json"), "[]");

            var paths = new ExternalPaths(Path.Combine(temp, "external"));
            SeedBootstrapper.EnsureSeeded(paths, seed);

            Assert.Equal("[]", File.ReadAllText(paths.ProductJsonPath));
        }
        finally
        {
            DeleteQuietly(temp);
        }
    }

    [Fact]
    public void EnsureSeeded_DoesNotOverwriteExistingFiles()
    {
        var temp = CreateTempDirectory();
        try
        {
            var seed = Path.Combine(temp, "seed");
            WriteSeedFile(seed, Path.Combine("data", "product.json"), "[]");

            var paths = new ExternalPaths(Path.Combine(temp, "external"));
            SeedBootstrapper.EnsureSeeded(paths, seed);
            File.WriteAllText(paths.ProductJsonPath, "[1]");
            SeedBootstrapper.EnsureSeeded(paths, seed);

            Assert.Equal("[1]", File.ReadAllText(paths.ProductJsonPath));
        }
        finally
        {
            DeleteQuietly(temp);
        }
    }

    [Fact]
    public void EnsureSeeded_CopiesAllFiveSeedFiles()
    {
        var temp = CreateTempDirectory();
        try
        {
            var seed = Path.Combine(temp, "seed");
            foreach (var relativePath in SeedRelativePaths)
            {
                WriteSeedFile(seed, relativePath, "seed:" + relativePath);
            }

            var paths = new ExternalPaths(Path.Combine(temp, "external"));
            SeedBootstrapper.EnsureSeeded(paths, seed);

            var targets = new[]
            {
                paths.ProductJsonPath,
                paths.PluginJsonPath,
                paths.CodeRootPath,
                paths.ServerRootPath,
                paths.JaNetfilterZipPath,
            };
            Assert.Equal(SeedRelativePaths.Length, targets.Length);

            for (var index = 0; index < SeedRelativePaths.Length; index++)
            {
                Assert.Equal("seed:" + SeedRelativePaths[index], File.ReadAllText(targets[index]));
            }
        }
        finally
        {
            DeleteQuietly(temp);
        }
    }

    [Fact]
    public void EnsureSeeded_IgnoresMissingSeedFiles()
    {
        var temp = CreateTempDirectory();
        try
        {
            var seed = Path.Combine(temp, "seed");
            Directory.CreateDirectory(seed);

            var paths = new ExternalPaths(Path.Combine(temp, "external"));
            SeedBootstrapper.EnsureSeeded(paths, seed);

            Assert.False(File.Exists(paths.ProductJsonPath));
            Assert.False(Directory.Exists(paths.Root));
        }
        finally
        {
            DeleteQuietly(temp);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "jls-seed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void WriteSeedFile(string seedDirectory, string relativePath, string content)
    {
        var fullPath = Path.Combine(seedDirectory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    private static void DeleteQuietly(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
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
