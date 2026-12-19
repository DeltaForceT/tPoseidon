using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public enum MapMusicIssue
{
    None,
    NoMap,
    NoTemplate,
    NothingLeft,
}

public sealed record MapMusicResult(bool Done, MapMusicIssue Issue)
{
    public static MapMusicResult Ok { get; } = new(true, MapMusicIssue.None);
}

public sealed record MapMusicChange(int Map, IReadOnlyList<string> Original, IReadOnlyList<string> Current);

public sealed class MapMusicSession
{
    private readonly Dictionary<int, string> _original;

    private readonly Func<string, IReadOnlyList<IReadOnlyDictionary<string, string>>?> _rows;

    private readonly Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>?> _cache = new(StringComparer.Ordinal);

    private OverridePack _draft;

    public MapMusicSession(IReadOnlyDictionary<int, string> maps, Func<string, IReadOnlyList<IReadOnlyDictionary<string, string>>?> rows, OverridePack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(rows);
        _original = new Dictionary<int, string>(maps);
        _rows = rows;
        _draft = pack?.Clone() ?? new OverridePack();
    }

    public OverridePack Pack => _draft;

    public IReadOnlyCollection<int> Maps => _original.Keys;

    public void ReplacePack(OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        _draft = pack.Clone();
    }

    public static MapMusicSession Open(LibConfigXmlReader baseline, OverridePack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        var maps = new Dictionary<int, string>();
        foreach (var row in baseline.LoadRawRows(MapMusicNames.MapTable))
        {
            if (row.TryGetValue(MapMusicNames.MapKey, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var map) && row.TryGetValue(MapMusicNames.MapField, out var table) && table.Trim().Length > 0)
            {
                maps[map] = table.Trim();
            }
        }

        return new MapMusicSession(maps, baseline.LoadRawRows, pack);
    }

    public string? OriginalTable(int map) => _original.GetValueOrDefault(map);

    public bool HasAreaTable(string table) => Rows(table) is { Count: > 0 };

    public IReadOnlyList<string> OriginalMusic(int map) => OriginalTable(map) is { } table ? MusicIn(table) : [];

    public string? CurrentTable(int map)
    {
        var row = MapMusicNames.MapRow(map);
        return _draft.TryGet(MapMusicNames.MapTable, row, MapMusicNames.MapField, out var table) ? table : OriginalTable(map);
    }

    public IReadOnlyList<string> CurrentMusic(int map) => CurrentTable(map) is { } table ? MusicIn(table) : [];

    public bool IsChanged(int map)
    {
        var row = MapMusicNames.MapRow(map);
        return _draft.Has(MapMusicNames.MapTable, row, MapMusicNames.MapField) || _draft.IsAdded(MapMusicNames.MapTable, row);
    }

    public IReadOnlyList<int> ChangedMaps => [.. _draft.Cells.Where(cell => cell.Table == MapMusicNames.MapTable && cell.Field == MapMusicNames.MapField).Select(cell => int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var map) ? map : 0).Where(map => map > 0).Distinct().Order()];

    public IReadOnlyList<MapMusicChange> Changes => [.. ChangedMaps.Select(map => new MapMusicChange(map, OriginalMusic(map), CurrentMusic(map)))];

    public bool CanSilence(int map) => Ambient(map).Count > 0;

    public MapMusicResult Set(int map, string? file)
    {
        if (map <= 0)
        {
            return new MapMusicResult(false, MapMusicIssue.NoMap);
        }

        var template = file is null ? null : Template();
        if (file is not null && template is null)
        {
            return new MapMusicResult(false, MapMusicIssue.NoTemplate);
        }

        var ambient = Ambient(map);
        if (file is null && ambient.Count == 0)
        {
            return new MapMusicResult(false, MapMusicIssue.NothingLeft);
        }

        var original = OriginalTable(map);
        Reset(map);
        var custom = MapMusicNames.CustomTable(map);
        _draft.AddTable(custom, original is not null && ambient.Count > 0 ? original : template?.Table ?? MapMusicNames.TemplateTable);
        foreach (var key in ambient)
        {
            _draft.AddRow(custom, key, MapMusicNames.Reference(original!, key));
        }

        if (file is not null)
        {
            var name = MapMusicNames.TemplateRow;
            for (var index = 2; ambient.Contains(name, StringComparer.Ordinal); index++)
            {
                name = MapMusicNames.TemplateRow + index.ToString(CultureInfo.InvariantCulture);
            }

            _draft.AddRow(custom, name, MapMusicNames.Reference(template!.Table, template.Row));
            _draft.Set(custom, name, MapMusicNames.FileField, MapMusicNames.FileValue(file));
        }

        var row = MapMusicNames.MapRow(map);
        if (original is not null)
        {
            _draft.SetOriginal(MapMusicNames.MapTable, row, MapMusicNames.MapField, original);
        }
        else
        {
            _draft.AddRow(MapMusicNames.MapTable, row, _original.Keys.Order().Select(MapMusicNames.MapRow).FirstOrDefault() ?? "1");
        }

        _draft.Set(MapMusicNames.MapTable, row, MapMusicNames.MapField, custom);
        return MapMusicResult.Ok;
    }

    public bool Reset(int map)
    {
        var row = MapMusicNames.MapRow(map);
        var changed = _draft.RemoveTable(MapMusicNames.CustomTable(map));
        if (_draft.IsAdded(MapMusicNames.MapTable, row))
        {
            return _draft.RemoveRow(MapMusicNames.MapTable, row) || changed;
        }

        var cell = _draft.Remove(MapMusicNames.MapTable, row, MapMusicNames.MapField);
        _draft.RemoveOriginal(MapMusicNames.MapTable, row, MapMusicNames.MapField);
        return cell || changed;
    }

    private List<string> Ambient(int map)
    {
        if (OriginalTable(map) is not { } table || Rows(table) is not { } rows)
        {
            return [];
        }

        var keys = new List<string>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var name = row.TryGetValue(MapMusicNames.AreaKey, out var value) ? value.Trim() : string.Empty;
            seen[name] = seen.GetValueOrDefault(name) + 1;
            if (!IsMusic(row))
            {
                keys.Add(MapMusicNames.RowKey(name, seen[name]));
            }
        }

        return keys;
    }

    private List<string> MusicIn(string table)
    {
        if (_draft.IsAddedTable(table))
        {
            var files = new List<string>();
            foreach (var added in _draft.AddedIn(table))
            {
                if (Source(table, added.Like) is not { } source || !IsMusic(source))
                {
                    continue;
                }

                var file = _draft.TryGet(table, added.Key, MapMusicNames.FileField, out var edited) ? edited : source.GetValueOrDefault(MapMusicNames.FileField, string.Empty);
                files.Add(MapMusicNames.FileOf(file.Trim()));
            }

            return files;
        }

        return Rows(table) is { } rows ? [.. rows.Where(IsMusic).Select(row => MapMusicNames.FileOf(row.GetValueOrDefault(MapMusicNames.FileField, string.Empty).Trim()))] : [];
    }

    private IReadOnlyDictionary<string, string>? Source(string table, string like)
    {
        var reference = MapMusicNames.SplitReference(like);
        if (reference is null)
        {
            return _draft.TryGetAddedTable(table, out var template) ? Nth(template, like) : null;
        }

        return Nth(reference.Value.Table, reference.Value.Key);
    }

    private IReadOnlyDictionary<string, string>? Nth(string table, string key)
    {
        var (name, occurrence) = MapMusicNames.SplitRowKey(key);
        if (Rows(table) is not { } rows)
        {
            return null;
        }

        var seen = 0;
        foreach (var row in rows)
        {
            if (row.TryGetValue(MapMusicNames.AreaKey, out var value) && string.Equals(value.Trim(), name, StringComparison.Ordinal) && ++seen == occurrence)
            {
                return row;
            }
        }

        return null;
    }

    private TemplateRef? Template()
    {
        if (Nth(MapMusicNames.TemplateTable, MapMusicNames.TemplateRow) is { } known && IsMusic(known))
        {
            return new TemplateRef(MapMusicNames.TemplateTable, MapMusicNames.TemplateRow);
        }

        foreach (var table in _original.Values.Distinct(StringComparer.Ordinal))
        {
            if (Rows(table) is not { } rows)
            {
                continue;
            }

            var music = rows.FirstOrDefault(row => IsMusic(row) && row.GetValueOrDefault("DailyValue", string.Empty).Trim() == "0/1/2/3");
            if (music is not null && music.TryGetValue(MapMusicNames.AreaKey, out var name))
            {
                return new TemplateRef(table, name.Trim());
            }
        }

        return null;
    }

    private IReadOnlyList<IReadOnlyDictionary<string, string>>? Rows(string table)
    {
        if (!_cache.TryGetValue(table, out var rows))
        {
            rows = _rows(table);
            _cache[table] = rows;
        }

        return rows;
    }

    private static bool IsMusic(IReadOnlyDictionary<string, string> row) => row.TryGetValue(MapMusicNames.KindField, out var kind) && string.Equals(kind.Trim(), MapMusicNames.MusicKind, StringComparison.Ordinal);

    private sealed record TemplateRef(string Table, string Row);
}
