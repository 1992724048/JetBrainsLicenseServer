using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using JetBrainsLicenseServer.Core.Storage;
using Microsoft.Extensions.Logging;

namespace JetBrainsLicenseServer.Core.Data;

public sealed class PluginCatalog
{
    private static readonly ReadOnlyCollection<PluginInfo> _emptyPlugins =
        Array.AsReadOnly(Array.Empty<PluginInfo>());

    private static readonly JsonSerializerOptions _readOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions _writeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly CatalogState _emptyState = CreateState([]);

    private readonly ExternalPaths _paths;
    private readonly ILogger<PluginCatalog> _logger;
    private readonly Lock _writeLock = new();
    private volatile CatalogState _state;

    public PluginCatalog(ExternalPaths paths, ILogger<PluginCatalog> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(logger);

        _paths = paths;
        _logger = logger;
        _state = LoadState(paths.PluginJsonPath, logger);
    }

    public IReadOnlyList<PluginInfo> Plugins => _state.Plugins;

    public string? FindProductCode(string pluginId)
    {
        ArgumentNullException.ThrowIfNull(pluginId);

        return _state.ProductCodesById.TryGetValue(pluginId, out string? productCode) ? productCode : null;
    }

    public IReadOnlyList<string> GetProductCodes()
    {
        List<string> codes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (PluginInfo plugin in _state.Plugins)
        {
            if (!string.IsNullOrWhiteSpace(plugin.ProductCode) && seen.Add(plugin.ProductCode))
            {
                codes.Add(plugin.ProductCode);
            }
        }

        return codes.AsReadOnly();
    }

    public void ReplaceAndSave(IReadOnlyList<PluginInfo> plugins)
    {
        ArgumentNullException.ThrowIfNull(plugins);

        PluginInfo[] items = [.. plugins];
        ReadOnlyCollection<PluginInfo> snapshot = Array.AsReadOnly(items);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(snapshot, _writeOptions);
        CatalogState state = CreateState(items);

        lock (_writeLock)
        {
            WriteAtomically(_paths.PluginJsonPath, json);
            _state = state;
            _logger.LogInformation("插件数据已保存，数量: {Count}", snapshot.Count);
        }
    }

    private static CatalogState LoadState(string path, ILogger<PluginCatalog> logger)
    {
        try
        {
            string json = File.ReadAllText(path);
            List<PluginInfo?>? loaded = JsonSerializer.Deserialize<List<PluginInfo?>>(json, _readOptions);
            if (loaded is null)
            {
                logger.LogWarning("插件数据文件内容为空，使用空列表：{Path}", path);
                return _emptyState;
            }

            return CreateState([.. loaded.OfType<PluginInfo>()]);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "加载插件数据失败，使用空列表：{Path}", path);
            return _emptyState;
        }
    }

    private static CatalogState CreateState(PluginInfo[] plugins)
    {
        IReadOnlyList<PluginInfo> list = plugins.Length == 0 ? _emptyPlugins : Array.AsReadOnly(plugins);
        Dictionary<string, string?> productCodesById = new(StringComparer.Ordinal);
        foreach (PluginInfo plugin in list)
        {
            productCodesById.TryAdd(plugin.Id.ToString(CultureInfo.InvariantCulture), plugin.ProductCode);
        }

        return new CatalogState(list, productCodesById);
    }

    private sealed record CatalogState(
        IReadOnlyList<PluginInfo> Plugins,
        Dictionary<string, string?> ProductCodesById);

    private static void WriteAtomically(string path, byte[] json)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporaryPath, json);
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch
        {
            TryDeleteFile(temporaryPath);
            throw;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
