namespace JetBrainsLicenseServer.Core.Storage;

public static class SeedBootstrapper
{
    private static readonly string[] SeededRelativePaths =
    [
        Path.Combine("data", "product.json"),
        Path.Combine("data", "plugin.json"),
        Path.Combine("certificate", "code-root.key"),
        Path.Combine("certificate", "server-root.key"),
        Path.Combine("agent", "ja-netfilter.zip"),
    ];

    public static void EnsureSeeded(ExternalPaths paths, string seedDirectory)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(seedDirectory);

        foreach (var relativePath in SeededRelativePaths)
        {
            var sourcePath = Path.Combine(seedDirectory, relativePath);
            if (!File.Exists(sourcePath))
            {
                continue;
            }

            var targetPath = Path.Combine(paths.Root, relativePath);
            if (File.Exists(targetPath))
            {
                continue;
            }

            var targetDirectory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            File.Copy(sourcePath, targetPath, overwrite: false);
        }
    }
}
