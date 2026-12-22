using System.Collections.ObjectModel;
using System.Text.Json;
using JetBrainsLicenseServer.Core.Storage;
using Microsoft.Extensions.Logging;

namespace JetBrainsLicenseServer.Core.Data;

public sealed class ProductCatalog
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly ReadOnlyCollection<ProductInfo> _emptyProducts =
        Array.AsReadOnly(Array.Empty<ProductInfo>());

    public ProductCatalog(ExternalPaths paths, ILogger<ProductCatalog> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(logger);

        Products = LoadProducts(paths.ProductJsonPath, logger);
    }

    public IReadOnlyList<ProductInfo> Products { get; }

    public IReadOnlyList<string> GetProductCodes()
    {
        List<string> codes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (ProductInfo product in Products)
        {
            if (string.IsNullOrWhiteSpace(product.ProductCode))
            {
                continue;
            }

            foreach (string code in product.ProductCode.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (seen.Add(code))
                {
                    codes.Add(code);
                }
            }
        }

        return codes.AsReadOnly();
    }

    private static ReadOnlyCollection<ProductInfo> LoadProducts(string path, ILogger<ProductCatalog> logger)
    {
        try
        {
            string json = File.ReadAllText(path);
            List<ProductInfo?>? loaded = JsonSerializer.Deserialize<List<ProductInfo?>>(json, _jsonOptions);
            if (loaded is null)
            {
                logger.LogWarning("产品数据文件内容为空，使用空列表：{Path}", path);
                return _emptyProducts;
            }

            List<ProductInfo> products = [.. loaded.OfType<ProductInfo>()];
            return products.Count == 0 ? _emptyProducts : Array.AsReadOnly(products.ToArray());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "加载产品数据失败，使用空列表：{Path}", path);
            return _emptyProducts;
        }
    }
}
