using tPoseidon.Core.DataCatalog.Store;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.DataCatalog;

public static class SharedCatalog
{
    public const string CacheDirectoryVariable = "MT_CATALOG_CACHE";

    public const string DataDirectoryVariable = "MT_DATA_DIR";

    private static readonly object Gate = new();

    private static readonly Dictionary<string, (StoreCatalog Catalog, string SupplementName, long Length, long Ticks, string PackStamp)> Open = new(StringComparer.OrdinalIgnoreCase);

    public static string DefaultCacheDirectory()
    {
        var configured = Environment.GetEnvironmentVariable(CacheDirectoryVariable);
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var dataDirectory = Environment.GetEnvironmentVariable(DataDirectoryVariable);
        return string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.Combine(Path.GetTempPath(), "tposeidon-catalog-cache")
            : Path.Combine(dataDirectory, "catalog-cache");
    }

    public static StoreCatalog For(string libconfigPath, string? cacheDirectory = null, CatalogSupplement? supplement = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        var key = Path.GetFullPath(libconfigPath);
        var name = supplement?.Name ?? string.Empty;
        lock (Gate)
        {
            var info = new FileInfo(key);
            var packStamp = PackStampOf(key);
            if (Open.TryGetValue(key, out var existing) && existing.Length == info.Length && existing.Ticks == info.LastWriteTimeUtc.Ticks && existing.PackStamp == packStamp)
            {
                if (existing.SupplementName == name || name.Length == 0) return existing.Catalog;
            }

            var catalog = StoreCatalog.Open(key, cacheDirectory ?? DefaultCacheDirectory(), supplement);
            Open[key] = (catalog, name, info.Length, info.LastWriteTimeUtc.Ticks, packStamp);
            return catalog;
        }
    }

    public static StoreCatalog OpenUnregistered(string libconfigPath, string? cacheDirectory, CatalogSupplement supplement)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        ArgumentNullException.ThrowIfNull(supplement);
        var key = Path.GetFullPath(libconfigPath);
        lock (Gate)
        {
            var info = new FileInfo(key);
            if (Open.TryGetValue(key, out var existing) && existing.Length == info.Length && existing.Ticks == info.LastWriteTimeUtc.Ticks && existing.SupplementName == supplement.Name && existing.PackStamp == PackStampOf(key)) return existing.Catalog;
        }

        return StoreCatalog.Open(key, cacheDirectory ?? DefaultCacheDirectory(), supplement);
    }

    public static void Register(string libconfigPath, StoreCatalog catalog, string supplementName)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        ArgumentNullException.ThrowIfNull(catalog);
        var key = Path.GetFullPath(libconfigPath);
        lock (Gate)
        {
            var info = new FileInfo(key);
            Open[key] = (catalog, supplementName, info.Length, info.LastWriteTimeUtc.Ticks, PackStampOf(key));
        }
    }

    public static string PackStampOf(string libconfigPath)
    {
        var info = new FileInfo(OverridePack.PathBeside(libconfigPath, OverridePack.FileName));
        return info.Exists ? info.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + info.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
    }

    public static void Reset()
    {
        lock (Gate) Open.Clear();
    }
}
