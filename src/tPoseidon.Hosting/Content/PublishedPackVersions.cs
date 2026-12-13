using System.Globalization;

namespace tPoseidon.Hosting.Content;

public static class PublishedPackVersions
{
    public static IReadOnlyDictionary<string, int> Read(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Parse(PublishHistory.Load(paths).Select(record => record.ContentPacks));
    }

    public static IReadOnlyDictionary<string, int> Parse(IEnumerable<string?> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var latest = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            foreach (var item in entry.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var at = item.LastIndexOf('@');
                if (at <= 0 || !int.TryParse(item[(at + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var version)) continue;
                var id = item[..at];
                if (!latest.TryGetValue(id, out var known) || version > known) latest[id] = version;
            }
        }

        return latest;
    }
}
