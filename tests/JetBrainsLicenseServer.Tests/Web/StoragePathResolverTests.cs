using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class StoragePathResolverTests
{
    private const string BaseDirectory = @"C:\x";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveExternalRoot_WhenBlank_DefaultsToBaseDirectoryExternal(string? configured)
    {
        string resolved = StoragePathResolver.ResolveExternalRoot(configured, BaseDirectory);

        Assert.Equal(Path.Combine(BaseDirectory, "external"), resolved);
    }

    [Fact]
    public void ResolveExternalRoot_WhenConfigured_ReturnsFullPath()
    {
        string resolved = StoragePathResolver.ResolveExternalRoot(@"D:\data", BaseDirectory);

        Assert.Equal(@"D:\data", resolved);
    }

    [Fact]
    public void ResolveExternalRoot_WhenRelative_ResolvesAgainstBaseDirectory()
    {
        string relative = Path.Combine("relative", "external");

        string resolved = StoragePathResolver.ResolveExternalRoot(relative, BaseDirectory);

        Assert.Equal(Path.GetFullPath(relative, BaseDirectory), resolved);
        Assert.Equal(Path.Combine(BaseDirectory, "relative", "external"), resolved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveExternalRoot_WhenBaseDirectoryBlank_ThrowsArgumentException(string? baseDirectory)
    {
        Assert.ThrowsAny<ArgumentException>(() => StoragePathResolver.ResolveExternalRoot(null, baseDirectory!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveSeedRoot_WhenBlank_DefaultsToBaseDirectorySeed(string? configured)
    {
        string resolved = StoragePathResolver.ResolveSeedRoot(configured, BaseDirectory);

        Assert.Equal(Path.Combine(BaseDirectory, "Seed"), resolved);
    }

    [Fact]
    public void ResolveSeedRoot_WhenConfigured_ReturnsFullPath()
    {
        string resolved = StoragePathResolver.ResolveSeedRoot(@"D:\seed", BaseDirectory);

        Assert.Equal(@"D:\seed", resolved);
    }

    [Fact]
    public void ResolveSeedRoot_WhenRelative_ResolvesAgainstBaseDirectory()
    {
        string relative = Path.Combine("relative", "Seed");

        string resolved = StoragePathResolver.ResolveSeedRoot(relative, BaseDirectory);

        Assert.Equal(Path.GetFullPath(relative, BaseDirectory), resolved);
        Assert.Equal(Path.Combine(BaseDirectory, "relative", "Seed"), resolved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveSeedRoot_WhenBaseDirectoryBlank_ThrowsArgumentException(string? baseDirectory)
    {
        Assert.ThrowsAny<ArgumentException>(() => StoragePathResolver.ResolveSeedRoot(null, baseDirectory!));
    }
}
