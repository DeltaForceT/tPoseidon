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

    public IReadOnlyList<string?> OriginalTimes(int map) => OriginalTable(map) is { } table ? TimesIn(table) : new string?[MapMusicNames.TimeCount];

    public IReadOnlyList<string?> CurrentTimes(int map) => CurrentTable(map) is { } table ? TimesIn(table) : new string?[MapMusicNames.TimeCount];

    public bool IsChanged(int map)
    {
        var row = MapMusicNames.MapRow(map);
        return _draft.Has(MapMusicNames.MapTable, row, MapMusicNames.MapField) || _draft.IsAdded(MapMusicNames.MapTable, row);
    }

    public IReadOnlyList<int> ChangedMaps => [.. _draft.Cells.Where(cell => cell.Table == MapMusicNames.MapTable && cell.Field == MapMusicNames.MapField).Select(cell => int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var map) ? map : 0).Where(map => map > 0).Distinct().Order()];

    public IReadOnlyList<MapMusicChange> Changes => [.. ChangedMaps.Select(map => new MapMusicChange(map, OriginalMusic(map), CurrentMusic(map)))];

    public bool CanSilence(int map) => Ambient(map).Count > 0;

    public MapMusicResult Set(int map, string? file) => SetTimes(map, [file, file, file, file]);

    public MapMusicResult SetTimes(int map, IReadOnlyList<string?> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (map <= 0)
        {
            return new MapMusicResult(false, MapMusicIssue.NoMap);
        }

        if (files.Count != MapMusicNames.TimeCount)
        {
            throw new ArgumentException("One file per time of day is needed.", nameof(files));
        }

        var groups = Group(files);
        var template = groups.Count == 0 ? null : Template();
        if (groups.Count > 0 && template is null)
        {
            return new MapMusicResult(false, MapMusicIssue.NoTemplate);
        }

        var ambient = Ambient(map);
        if (groups.Count == 0 && ambient.Count == 0)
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

        var taken = new List<string>(ambient);
        foreach (var (file, times) in groups)
        {
            var name = MapMusicNames.RowName(times[0]);
            for (var index = 2; taken.Contains(name, StringComparer.Ordinal); index++)
            {
                name = MapMusicNames.RowName(times[0]) + index.ToString(CultureInfo.InvariantCulture);
            }

            taken.Add(name);
            _draft.AddRow(custom, name, MapMusicNames.Reference(template!.Table, template.Row));
            _draft.Set(custom, name, MapMusicNames.FileField, MapMusicNames.FileValue(file));
            if (times.Count < MapMusicNames.TimeCount)
            {
                _draft.Set(custom, name, MapMusicNames.DailyField, MapMusicNames.TimeIndexes(times));
                _draft.Set(custom, name, MapMusicNames.FlagField, MapMusicNames.TimeFlags(times));
                for (var time = 0; time < MapMusicNames.TimeCount; time++)
                {
                    _draft.Set(custom, name, MapMusicNames.VolumeField(time), times.Contains(time) && time > 0 ? MapMusicNames.SoftVolume : MapMusicNames.QuietVolume);
                }
            }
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

    private static List<(string File, IReadOnlyList<int> Times)> Group(IReadOnlyList<string?> files)
    {
        var groups = new List<(string File, IReadOnlyList<int> Times)>();
        for (var time = 0; time < files.Count; time++)
        {
            if (files[time] is not { Length: > 0 } file)
            {
                continue;
            }

            var at = groups.FindIndex(group => string.Equals(group.File, file, StringComparison.Ordinal));
            if (at < 0)
            {
                groups.Add((file, [time]));
            }
            else
            {
                groups[at] = (file, [.. groups[at].Times, time]);
            }
        }

        return groups;
    }

    private List<string> MusicIn(string table) => [.. MusicRows(table).Select(row => row.File).Distinct(StringComparer.Ordinal)];

    private string?[] TimesIn(string table)
    {
        var times = new string?[MapMusicNames.TimeCount];
        foreach (var (file, mask) in MusicRows(table))
        {
            for (var time = 0; time < times.Length; time++)
            {
                if ((mask >> time & 1) != 0)
                {
                    times[time] ??= file;
                }
            }
        }

        return times;
    }

    private List<(string File, int Mask)> MusicRows(string table)
    {
        var result = new List<(string File, int Mask)>();
        if (_draft.IsAddedTable(table))
        {
            foreach (var added in _draft.AddedIn(table))
            {
                if (Source(table, added.Like) is not { } source || !IsMusic(source))
                {
                    continue;
                }

                var file = _draft.TryGet(table, added.Key, MapMusicNames.FileField, out var edited) ? edited : source.GetValueOrDefault(MapMusicNames.FileField, string.Empty);
                var flag = _draft.TryGet(table, added.Key, MapMusicNames.FlagField, out var changed) ? changed : source.GetValueOrDefault(MapMusicNames.FlagField, string.Empty);
                result.Add((MapMusicNames.FileOf(file.Trim()), MapMusicNames.Mask(flag)));
            }

            return result;
        }

        if (Rows(table) is { } rows)
        {
            foreach (var row in rows.Where(IsMusic))
            {
                result.Add((MapMusicNames.FileOf(row.GetValueOrDefault(MapMusicNames.FileField, string.Empty).Trim()), MapMusicNames.Mask(row.GetValueOrDefault(MapMusicNames.FlagField, string.Empty))));
            }
        }

        return result;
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

            var music = rows.FirstOrDefault(row => IsMusic(row) && row.GetValueOrDefault(MapMusicNames.DailyField, string.Empty).Trim() == "0/1/2/3");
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
