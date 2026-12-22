namespace JetBrainsLicenseServer.Core.Storage;

public static class SeedBootstrapper
{
    public static void EnsureSeeded(ExternalPaths paths, string seedDirectory)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(seedDirectory);

        string[] targetPaths =
        [
            paths.ProductJsonPath,
            paths.PluginJsonPath,
            paths.CodeRootPath,
            paths.ServerRootPath,
            paths.JaNetfilterZipPath,
        ];

        foreach (string targetPath in targetPaths)
        {
            string relativePath = Path.GetRelativePath(paths.Root, targetPath);
            string sourcePath = Path.Combine(seedDirectory, relativePath);
            if (!File.Exists(sourcePath))
            {
                continue;
            }

            if (File.Exists(targetPath))
            {
                continue;
            }

            string? targetDirectory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            CopySeedFile(sourcePath, targetPath);
        }
    }

    internal static void CopySeedFile(string sourcePath, string targetPath)
    {
        try
        {
            File.Copy(sourcePath, targetPath, overwrite: false);
        }
        catch (IOException) when (File.Exists(targetPath))
        {
            // 并发种子写入时目标文件已被创建，视为已就位
        }
    }
}
