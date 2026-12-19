using System.Collections.Concurrent;

namespace tPoseidon.Core.LibConfig;

public sealed class PackOverrides
{
    private static readonly ConcurrentDictionary<string, (long Length, long Ticks, PackOverrides Overrides)> Cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly OverridePack _pack;

    private PackOverrides(OverridePack pack)
    {
        _pack = pack;
    }

    public static PackOverrides None { get; } = new(new OverridePack { Enabled = false });

    public bool IsActive => _pack.Enabled && _pack.Count > 0 || _pack.OriginalCount > 0;

    public int CellCount => _pack.Enabled ? _pack.Count : 0;

    public string PackName => _pack.Name;

    public OverridePack Snapshot() => _pack.Clone();

    public static PackOverrides From(OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return new PackOverrides(pack.Clone());
    }

    public static PackOverrides ForLibConfigSource(string libconfigSourcePath, string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigSourcePath);
        var path = OverridePack.PathBeside(libconfigSourcePath, fileName);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            Cache.TryRemove(path, out _);
            return None;
        }

        var ticks = info.LastWriteTimeUtc.Ticks;
        if (Cache.TryGetValue(path, out var known) && known.Length == info.Length && known.Ticks == ticks)
        {
            return known.Overrides;
        }

        var loaded = new PackOverrides(OverridePack.Load(path));
        Cache[path] = (info.Length, ticks, loaded);
        return loaded;
    }

    public IReadOnlyDictionary<int, int> IntCells(string table, string field)
    {
        var found = new Dictionary<int, int>();
        if (!_pack.Enabled)
        {
            return found;
        }

        foreach (var cell in _pack.Cells)
        {
            if (cell.Table == table && cell.Field == field && int.TryParse(cell.Row, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var id) && int.TryParse(cell.Value.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value))
            {
                found[id] = value;
            }
        }

        return found;
    }
    public IReadOnlyDictionary<int, long> LongCells(IEnumerable<string> tables, string field)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var found = new Dictionary<int, long>();
        if (!_pack.Enabled)
        {
            return found;
        }

        var wanted = tables.ToHashSet(StringComparer.Ordinal);
        foreach (var cell in _pack.Cells)
        {
            if (cell.Field == field && wanted.Contains(cell.Table) && int.TryParse(cell.Row, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var id) && long.TryParse(cell.Value.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value))
            {
                found[id] = value;
            }
        }

        return found;
    }

    public SkillFormulaSet Formulas() => SkillFormulaSet.From(_pack);

    public bool Sets(string table, string row, string field) => _pack.Enabled && _pack.Has(table, row, field);

    public IReadOnlyList<AddedRow> Added(string table) => _pack.Enabled ? _pack.AddedIn(table) : [];

    public void Each(string table, string keyField, Action<Action<IReadOnlyDictionary<string, string>>> enumerate, Action<IReadOnlyDictionary<string, string>> handler)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentException.ThrowIfNullOrEmpty(keyField);
        ArgumentNullException.ThrowIfNull(enumerate);
        ArgumentNullException.ThrowIfNull(handler);
        var added = Added(table);
        if (!IsActive && added.Count == 0)
        {
            enumerate(handler);
            return;
        }

        var likes = added.Select(row => row.Like).ToHashSet(StringComparer.Ordinal);
        var present = new HashSet<string>(StringComparer.Ordinal);
        var sources = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        enumerate(row =>
        {
            var key = row.TryGetValue(keyField, out var raw) ? raw.Trim() : string.Empty;
            if (added.Count > 0)
            {
                present.Add(key);
                if (likes.Contains(key))
                {
                    sources[key] = new Dictionary<string, string>(row, StringComparer.Ordinal);
                }
            }

            handler(Apply(table, key, row));
        });
        foreach (var row in added)
        {
            if (present.Contains(row.Key) || !sources.TryGetValue(row.Like, out var source))
            {
                continue;
            }

            var copy = new Dictionary<string, string>(source, StringComparer.Ordinal) { [keyField] = row.Key };
            handler(Apply(table, row.Key, copy));
        }
    }

    public IReadOnlyDictionary<string, string> Apply(string table, string rowKey, IReadOnlyDictionary<string, string> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (!IsActive)
        {
            return columns;
        }

        Dictionary<string, string>? patched = null;
        foreach (var field in columns.Keys)
        {
            if (_pack.Enabled && _pack.TryGet(table, rowKey, field, out var value) || _pack.TryGetOriginal(table, rowKey, field, out value!))
            {
                patched ??= new Dictionary<string, string>(columns, StringComparer.Ordinal);
                patched[field] = value;
            }
        }

        return patched ?? columns;
    }
}
