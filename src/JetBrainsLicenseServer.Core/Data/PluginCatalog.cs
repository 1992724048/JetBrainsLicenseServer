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

    private readonly ExternalPaths _paths;
    private readonly ILogger<PluginCatalog> _logger;
    private readonly Lock _writeLock = new();
    private volatile IReadOnlyList<PluginInfo> _plugins;

    public PluginCatalog(ExternalPaths paths, ILogger<PluginCatalog> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(logger);

        _paths = paths;
        _logger = logger;
        _plugins = LoadPlugins(paths.PluginJsonPath, logger);
    }

    public IReadOnlyList<PluginInfo> Plugins => _plugins;

    public string? FindProductCode(string pluginId)
    {
        ArgumentNullException.ThrowIfNull(pluginId);

        foreach (PluginInfo plugin in _plugins)
        {
            if (string.Equals(plugin.Id.ToString(CultureInfo.InvariantCulture), pluginId, StringComparison.Ordinal))
            {
                return plugin.ProductCode;
            }
        }

        return null;
    }

    public IReadOnlyList<string> GetProductCodes()
    {
        List<string> codes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (PluginInfo plugin in _plugins)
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

        ReadOnlyCollection<PluginInfo> snapshot = Array.AsReadOnly(plugins.ToArray());
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(snapshot, _writeOptions);

        lock (_writeLock)
        {
            WriteAtomically(_paths.PluginJsonPath, json);
            _plugins = snapshot;
            _logger.LogInformation("插件数据已保存，数量: {Count}", snapshot.Count);
        }
    }

    private static ReadOnlyCollection<PluginInfo> LoadPlugins(string path, ILogger<PluginCatalog> logger)
    {
        try
        {
            string json = File.ReadAllText(path);
            List<PluginInfo>? plugins = JsonSerializer.Deserialize<List<PluginInfo>>(json, _readOptions);
            if (plugins is null)
            {
                logger.LogWarning("插件数据文件内容为空，使用空列表：{Path}", path);
                return _emptyPlugins;
            }

            return plugins.Count == 0 ? _emptyPlugins : Array.AsReadOnly(plugins.ToArray());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "加载插件数据失败，使用空列表：{Path}", path);
            return _emptyPlugins;
        }
    }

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
