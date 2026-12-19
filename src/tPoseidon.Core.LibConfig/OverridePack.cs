using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.LibConfig;

public sealed record OverrideCell(string Table, string Row, string Field, string Value);

public sealed record AddedRow(string Table, string Key, string Like);

public sealed record AddedTable(string Name, string Like);

public sealed record PackExportHeader(string Format, int Version, DateTime? Created, IReadOnlyList<string> Sections);

public sealed class OverridePack
{
    public const string FileName = "game-pack.json";

    public const string DefaultName = "My changes";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, string>>> _cells = new(StringComparer.Ordinal);

    private readonly SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, string>>> _originals = new(StringComparer.Ordinal);

    private readonly SortedDictionary<string, SortedDictionary<string, string>> _added = new(StringComparer.Ordinal);

    private readonly SortedDictionary<string, string> _addedTables = new(StringComparer.Ordinal);

    private static long _stampSource;

    private long _stamp = Interlocked.Increment(ref _stampSource);

    public long Stamp => _stamp;

    public string Name { get; set; } = DefaultName;

    public bool Enabled { get; set; } = true;

    public int OriginalCount => _originals.Values.Sum(rows => rows.Values.Sum(fields => fields.Count));

    public IEnumerable<OverrideCell> Originals => _originals.SelectMany(table => table.Value.SelectMany(row => row.Value.Select(field => new OverrideCell(table.Key, row.Key, field.Key, field.Value))));

    public int AddedCount => _added.Values.Sum(rows => rows.Count);

    public IEnumerable<AddedRow> AddedRows => _added.SelectMany(table => table.Value.Select(row => new AddedRow(table.Key, row.Key, row.Value)));

    public IEnumerable<AddedTable> AddedTables => _addedTables.Select(table => new AddedTable(table.Key, table.Value));

    public int Count => _cells.Values.Sum(rows => rows.Values.Sum(fields => fields.Count)) + AddedCount + _addedTables.Count;

    public IEnumerable<OverrideCell> Cells => _cells.SelectMany(table => table.Value.SelectMany(row => row.Value.Select(field => new OverrideCell(table.Key, row.Key, field.Key, field.Value))));

    public static string PathBeside(string libconfigSourcePath, string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigSourcePath);
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        var directory = Path.GetDirectoryName(Path.GetFullPath(libconfigSourcePath)) ?? string.Empty;
        return Path.Combine(directory, fileName);
    }

    public static OverridePack Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            return new OverridePack();
        }

        using var stream = File.OpenRead(path);
        var file = JsonSerializer.Deserialize<SkillPackFile>(stream, JsonOptions) ?? new SkillPackFile();
        var pack = new OverridePack { Name = string.IsNullOrWhiteSpace(file.Name) ? DefaultName : file.Name, Enabled = file.Enabled };
        foreach (var (table, rows) in file.Cells ?? [])
        {
            foreach (var (row, fields) in rows ?? [])
            {
                foreach (var (field, value) in fields ?? [])
                {
                    if (value is not null)
                    {
                        pack.Set(table, row, field, value);
                    }
                }
            }
        }

        foreach (var (table, rows) in file.Originals ?? [])
        {
            foreach (var (row, fields) in rows ?? [])
            {
                foreach (var (field, value) in fields ?? [])
                {
                    if (value is not null)
                    {
                        pack.SetOriginal(table, row, field, value);
                    }
                }
            }
        }

        foreach (var (name, like) in file.AddedTables ?? [])
        {
            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(like))
            {
                pack.AddTable(name, like);
            }
        }

        foreach (var (table, rows) in file.Added ?? [])
        {
            foreach (var (key, like) in rows ?? [])
            {
                if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(like))
                {
                    pack.AddRow(table, key, like);
                }
            }
        }

        return pack;
    }

    public void Save(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Write(path, null);
    }

    public void SaveExport(string path, string format, int version, DateTime created, IReadOnlyList<string> sections)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Write(path, new PackExportHeader(format, version, created, sections));
    }

    public static bool TryReadExport(string path, out PackExportHeader? header, out OverridePack pack)
    {
        header = null;
        pack = new OverridePack();
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var file = JsonSerializer.Deserialize<SkillPackFile>(stream, JsonOptions);
            if (file?.Format is not { Length: > 0 } format)
            {
                return false;
            }

            header = new PackExportHeader(format, file.Version ?? 0, file.Created, file.Sections ?? []);
            pack = Load(path);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Write(string path, PackExportHeader? header)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var file = new SkillPackFile
        {
            Name = Name,
            Enabled = Enabled,
            Cells = Plain(_cells),
            Originals = Plain(_originals),
            Added = _added.Count == 0 ? null : _added.ToDictionary(table => table.Key, table => table.Value.ToDictionary(row => row.Key, row => row.Value, StringComparer.Ordinal), StringComparer.Ordinal),
            AddedTables = _addedTables.Count == 0 ? null : new Dictionary<string, string>(_addedTables, StringComparer.Ordinal),
            Format = header?.Format,
            Version = header?.Version,
            Created = header?.Created,
            Sections = header is null ? null : [.. header.Sections],
        };
        var temporary = path + ".new";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(file, JsonOptions));
        File.Move(temporary, path, overwrite: true);
    }

    public OverridePack Clone()
    {
        var copy = new OverridePack { Name = Name, Enabled = Enabled };
        foreach (var cell in Cells)
        {
            copy.Set(cell.Table, cell.Row, cell.Field, cell.Value);
        }

        foreach (var cell in Originals)
        {
            copy.SetOriginal(cell.Table, cell.Row, cell.Field, cell.Value);
        }

        foreach (var table in AddedTables)
        {
            copy.AddTable(table.Name, table.Like);
        }

        foreach (var added in AddedRows)
        {
            copy.AddRow(added.Table, added.Key, added.Like);
        }

        return copy;
    }

    public void TakeTables(OverridePack source, Func<string, bool> tables)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(tables);
        Touch();
        foreach (var table in _cells.Keys.Concat(_originals.Keys).Concat(_added.Keys).Concat(_addedTables.Keys).Where(tables).Distinct(StringComparer.Ordinal).ToList())
        {
            _cells.Remove(table);
            _originals.Remove(table);
            _added.Remove(table);
            _addedTables.Remove(table);
        }

        foreach (var table in source.AddedTables.Where(table => tables(table.Name)))
        {
            AddTable(table.Name, table.Like);
        }

        foreach (var cell in source.Cells.Where(cell => tables(cell.Table)))
        {
            Set(cell.Table, cell.Row, cell.Field, cell.Value);
        }

        foreach (var cell in source.Originals.Where(cell => tables(cell.Table)))
        {
            SetOriginal(cell.Table, cell.Row, cell.Field, cell.Value);
        }

        foreach (var added in source.AddedRows.Where(added => tables(added.Table)))
        {
            AddRow(added.Table, added.Key, added.Like);
        }
    }

    public bool TryGet(string table, string row, string field, out string value)
    {
        value = string.Empty;
        return _cells.TryGetValue(table, out var rows) && rows.TryGetValue(row, out var fields) && fields.TryGetValue(field, out value!);
    }

    public string Fingerprint()
    {
        var text = new System.Text.StringBuilder();
        text.Append(Enabled ? "on" : "off");
        foreach (var cell in Cells)
        {
            text.Append('\n').Append(cell.Table).Append('/').Append(cell.Row).Append('/').Append(cell.Field).Append('=').Append(cell.Value);
        }

        foreach (var table in AddedTables)
        {
            text.Append('\n').Append('#').Append(table.Name).Append('=').Append(table.Like);
        }

        foreach (var added in AddedRows)
        {
            text.Append('\n').Append('+').Append(added.Table).Append('/').Append(added.Key).Append('=').Append(added.Like);
        }

        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString())));
    }

    public void SetOriginal(string table, string row, string field, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentException.ThrowIfNullOrEmpty(row);
        ArgumentException.ThrowIfNullOrEmpty(field);
        ArgumentNullException.ThrowIfNull(value);
        Touch();
        Put(_originals, table, row, field, value, replace: false);
    }

    public bool RemoveOriginal(string table, string row, string field)
    {
        if (!_originals.TryGetValue(table, out var rows) || !rows.TryGetValue(row, out var fields) || !fields.Remove(field))
        {
            return false;
        }

        if (fields.Count == 0)
        {
            rows.Remove(row);
        }

        if (rows.Count == 0)
        {
            _originals.Remove(table);
        }

        Touch();
        return true;
    }

    public bool TryGetOriginal(string table, string row, string field, out string value)
    {
        value = string.Empty;
        return _originals.TryGetValue(table, out var rows) && rows.TryGetValue(row, out var fields) && fields.TryGetValue(field, out value!);
    }

    public bool HasTable(string table) => _cells.ContainsKey(table);

    public void AddTable(string table, string like)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentException.ThrowIfNullOrEmpty(like);
        Touch();
        _addedTables[table] = like;
    }

    public bool IsAddedTable(string table) => _addedTables.ContainsKey(table);

    public bool TryGetAddedTable(string table, out string like)
    {
        like = string.Empty;
        return _addedTables.TryGetValue(table, out like!);
    }

    public bool RemoveTable(string table)
    {
        if (!_addedTables.Remove(table))
        {
            return false;
        }

        Touch();
        _added.Remove(table);
        _cells.Remove(table);
        _originals.Remove(table);
        return true;
    }

    public void AddRow(string table, string key, string like)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentException.ThrowIfNullOrEmpty(like);
        Touch();
        if (!_added.TryGetValue(table, out var rows))
        {
            rows = new SortedDictionary<string, string>(RowOrder.Instance);
            _added[table] = rows;
        }

        rows[key] = like;
    }

    public bool TryGetAdded(string table, string key, out string like)
    {
        like = string.Empty;
        return _added.TryGetValue(table, out var rows) && rows.TryGetValue(key, out like!);
    }

    public bool IsAdded(string table, string key) => TryGetAdded(table, key, out _);

    public IReadOnlyList<AddedRow> AddedIn(string table) =>
        _added.TryGetValue(table, out var rows) ? [.. rows.Select(row => new AddedRow(table, row.Key, row.Value))] : [];

    public bool RemoveRow(string table, string key)
    {
        Touch();
        if (!_added.TryGetValue(table, out var rows) || !rows.Remove(key))
        {
            return false;
        }

        if (rows.Count == 0)
        {
            _added.Remove(table);
        }

        foreach (var field in Cells.Where(cell => cell.Table == table && cell.Row == key).Select(cell => cell.Field).ToList())
        {
            Remove(table, key, field);
        }

        if (_originals.TryGetValue(table, out var originals) && originals.Remove(key) && originals.Count == 0)
        {
            _originals.Remove(table);
        }

        return true;
    }

    public bool TryGetRow(string table, string row, out IReadOnlyDictionary<string, string> fields)
    {
        if (_cells.TryGetValue(table, out var rows) && rows.TryGetValue(row, out var found))
        {
            fields = found;
            return true;
        }

        fields = new Dictionary<string, string>();
        return false;
    }

    public bool Has(string table, string row, string field) => TryGet(table, row, field, out _);

    public void Set(string table, string row, string field, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentException.ThrowIfNullOrEmpty(row);
        ArgumentException.ThrowIfNullOrEmpty(field);
        ArgumentNullException.ThrowIfNull(value);
        Touch();
        Put(_cells, table, row, field, value, replace: true);
    }

    private void Touch() => _stamp = Interlocked.Increment(ref _stampSource);

    private static void Put(SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, string>>> store, string table, string row, string field, string value, bool replace)
    {
        if (!store.TryGetValue(table, out var rows))
        {
            rows = new SortedDictionary<string, SortedDictionary<string, string>>(RowOrder.Instance);
            store[table] = rows;
        }

        if (!rows.TryGetValue(row, out var fields))
        {
            fields = new SortedDictionary<string, string>(StringComparer.Ordinal);
            rows[row] = fields;
        }

        if (replace || !fields.ContainsKey(field))
        {
            fields[field] = value;
        }
    }

    private static Dictionary<string, Dictionary<string, Dictionary<string, string>>> Plain(SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, string>>> store) =>
        store.ToDictionary(
            table => table.Key,
            table => table.Value.ToDictionary(row => row.Key, row => row.Value.ToDictionary(field => field.Key, field => field.Value, StringComparer.Ordinal), StringComparer.Ordinal),
            StringComparer.Ordinal);

    public bool Remove(string table, string row, string field)
    {
        Touch();
        if (!_cells.TryGetValue(table, out var rows) || !rows.TryGetValue(row, out var fields) || !fields.Remove(field))
        {
            return false;
        }

        if (fields.Count == 0)
        {
            rows.Remove(row);
        }

        if (rows.Count == 0)
        {
            _cells.Remove(table);
        }

        return true;
    }

    public void Clear()
    {
        Touch();
        _cells.Clear();
        _added.Clear();
        _addedTables.Clear();
    }

    public bool SameAs(OverridePack other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Name == other.Name && Enabled == other.Enabled && SameCells(other) && Originals.SequenceEqual(other.Originals);
    }

    public bool SameCells(OverridePack other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Cells.SequenceEqual(other.Cells) && AddedRows.SequenceEqual(other.AddedRows) && AddedTables.SequenceEqual(other.AddedTables);
    }

    private sealed class RowOrder : IComparer<string>
    {
        public static RowOrder Instance { get; } = new();

        public int Compare(string? x, string? y) =>
            int.TryParse(x, out var left) && int.TryParse(y, out var right) ? left.CompareTo(right) : string.CompareOrdinal(x, y);
    }

    private sealed class SkillPackFile
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = DefaultName;

        [JsonPropertyName("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonPropertyName("cells")]
        public Dictionary<string, Dictionary<string, Dictionary<string, string>>>? Cells { get; set; }

        [JsonPropertyName("originals")]
        public Dictionary<string, Dictionary<string, Dictionary<string, string>>>? Originals { get; set; }

        [JsonPropertyName("added")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, Dictionary<string, string>>? Added { get; set; }

        [JsonPropertyName("addedTables")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string>? AddedTables { get; set; }

        [JsonPropertyName("format")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Format { get; set; }

        [JsonPropertyName("version")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Version { get; set; }

        [JsonPropertyName("created")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? Created { get; set; }

        [JsonPropertyName("sections")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Sections { get; set; }

    }
}
