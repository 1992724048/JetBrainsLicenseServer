using System.IO.Compression;
using System.Security.Cryptography;

namespace JetBrainsLicenseServer.Web.Services;

public static class EmbeddedPayloadBootstrapper
{
    public const string PayloadResourceName = "JetBrainsLicenseServer.payload.zip";
    public const string StampFileName = "payload.stamp";
    public const string ManifestFileName = "JetBrainsLicenseServer.staticwebassets.endpoints.json";

    private const string AppSettingsFileName = "appsettings.json";
    private const string WwwRootDirectoryName = "wwwroot";

    public static bool EnsureExtracted(Stream? payload, string targetDirectory)
    {
        if (payload is null)
        {
            return false;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);
        string targetRoot = Path.GetFullPath(targetDirectory);

        byte[] payloadBytes = ReadAllBytes(payload);
        string stamp = Convert.ToHexString(SHA256.HashData(payloadBytes));

        string stampPath = Path.Combine(targetRoot, StampFileName);
        string manifestPath = Path.Combine(targetRoot, ManifestFileName);
        if (File.Exists(manifestPath)
            && File.Exists(stampPath)
            && string.Equals(File.ReadAllText(stampPath).Trim(), stamp, StringComparison.Ordinal))
        {
            return false;
        }

        Directory.CreateDirectory(targetRoot);
        string wwwrootPath = Path.Combine(targetRoot, WwwRootDirectoryName);
        if (Directory.Exists(wwwrootPath))
        {
            Directory.Delete(wwwrootPath, recursive: true);
        }

        string appSettingsPath = Path.Combine(targetRoot, AppSettingsFileName);
        using var archiveStream = new MemoryStream(payloadBytes, writable: false);
        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            ExtractEntry(entry, targetRoot, appSettingsPath);
        }

        File.WriteAllText(stampPath, stamp);
        return true;
    }

    private static byte[] ReadAllBytes(Stream payload)
    {
        using var buffer = new MemoryStream();
        payload.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static void ExtractEntry(ZipArchiveEntry entry, string targetRoot, string appSettingsPath)
    {
        if (string.IsNullOrEmpty(entry.Name))
        {
            return;
        }

        string destinationPath = Path.GetFullPath(Path.Combine(targetRoot, entry.FullName));
        if (!IsWithinDirectory(destinationPath, targetRoot))
        {
            throw new InvalidDataException($"内嵌 payload 条目路径非法: {entry.FullName}");
        }

        string normalizedEntryName = entry.FullName.Replace('\\', '/');
        if (string.Equals(normalizedEntryName, AppSettingsFileName, StringComparison.OrdinalIgnoreCase)
            && File.Exists(appSettingsPath))
        {
            return;
        }

        string? destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        entry.ExtractToFile(destinationPath, overwrite: true);
    }

    private static bool IsWithinDirectory(string path, string directory)
    {
        string normalizedDirectory = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return path.StartsWith(normalizedDirectory, StringComparison.OrdinalIgnoreCase);
    }
}
