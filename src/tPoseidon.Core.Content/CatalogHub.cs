using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public static class CatalogHub
{
    private static long _generation;

    public static event Action<string>? Changed;

    public static long Generation => Interlocked.Read(ref _generation);

    public static void Notify(string source)
    {
        Interlocked.Increment(ref _generation);
        Changed?.Invoke(source);
    }

    public static string Stamp(string libConfigPath, string dataDirectory, params string[] extraFiles)
    {
        ArgumentException.ThrowIfNullOrEmpty(libConfigPath);
        var parts = new List<string>();
        Add(parts, libConfigPath);
        Add(parts, OverridePack.PathBeside(libConfigPath, OverridePack.FileName));
        foreach (var extra in extraFiles)
        {
            Add(parts, extra);
        }

        if (!string.IsNullOrEmpty(dataDirectory))
        {
            var folder = Path.Combine(dataDirectory, ServerContentSettings.FolderName);
            if (Directory.Exists(folder))
            {
                foreach (var file in ContentChecker.FindPackFiles(folder))
                {
                    Add(parts, file);
                }
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", parts))), 0, 8).ToLowerInvariant();
    }

    private static void Add(List<string> parts, string path)
    {
        var info = new FileInfo(Path.GetFullPath(path));
        parts.Add(info.Exists ? string.Create(CultureInfo.InvariantCulture, $"{info.FullName}:{info.Length}:{info.LastWriteTimeUtc.Ticks}") : info.FullName + ":-");
    }
}

public sealed class CatalogFollower
{
    private string? _stamp;
    private long _generation = -1;

    public bool IsCurrent(string stamp) => _stamp is not null && string.Equals(_stamp, stamp, StringComparison.Ordinal) && _generation == CatalogHub.Generation;

    public void Accept(string stamp)
    {
        _stamp = stamp;
        _generation = CatalogHub.Generation;
    }

    public void Forget()
    {
        _stamp = null;
    }
}

public static class CatalogSources
{
    public const string GameData = "game-data";
    public const string Fashion = "fashion";
    public const string ContentPacks = "content-packs";
    public const string MapEditor = "map-editor";
    public const string QuestEditor = "quest-editor";
    public const string Shops = "shops";
}
