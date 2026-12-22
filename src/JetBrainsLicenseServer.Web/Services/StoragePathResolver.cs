namespace JetBrainsLicenseServer.Web.Services;

public static class StoragePathResolver
{
    private const string DefaultExternalDirectoryName = "external";
    private const string DefaultSeedDirectoryName = "Seed";

    public static string ResolveExternalRoot(string? configured, string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        if (string.IsNullOrWhiteSpace(configured))
        {
            return Path.Combine(baseDirectory, DefaultExternalDirectoryName);
        }

        return Path.GetFullPath(configured, baseDirectory);
    }

    public static string ResolveSeedRoot(string? configured, string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        if (string.IsNullOrWhiteSpace(configured))
        {
            return Path.Combine(baseDirectory, DefaultSeedDirectoryName);
        }

        return Path.GetFullPath(configured, baseDirectory);
    }
}
