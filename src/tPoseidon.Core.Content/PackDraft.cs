using System.Text.RegularExpressions;

namespace tPoseidon.Core.Content;

public sealed class DraftRow
{
    private readonly List<(string Column, string Value)> _cells = [];

    public IReadOnlyList<(string Column, string Value)> Cells => _cells;

    public string? Get(string column) => _cells.Where(cell => string.Equals(cell.Column, column, StringComparison.Ordinal)).Select(cell => cell.Value).FirstOrDefault();

    public bool Has(string column) => _cells.Exists(cell => string.Equals(cell.Column, column, StringComparison.Ordinal));

    public void Set(string column, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        ArgumentNullException.ThrowIfNull(value);
        var index = _cells.FindIndex(cell => string.Equals(cell.Column, column, StringComparison.Ordinal));
        if (index >= 0) _cells[index] = (column, value);
        else _cells.Add((column, value));
    }

    public bool Remove(string column) => _cells.RemoveAll(cell => string.Equals(cell.Column, column, StringComparison.Ordinal)) > 0;

    internal PackRow ToRow() => new(0, 0, _cells.Select(cell => new PackCell(cell.Column, cell.Value, 0, 0)).ToList());

    internal static DraftRow From(PackRow row)
    {
        var result = new DraftRow();
        foreach (var cell in row.Cells) result.Set(cell.Column, cell.Value);
        return result;
    }
}

public sealed class DraftTable(string name, string? like)
{
    public string Name { get; } = name;

    public string? Like { get; set; } = like;

    public List<DraftRow> Rows { get; } = [];

    public List<DraftRow> Overrides { get; } = [];

    public List<string> Removals { get; } = [];

    internal PackTable ToTable() => new(Name, Like, Rows.Select(row => row.ToRow()).ToList(), 0, 0)
    {
        Overrides = Overrides.Select(row => row.ToRow()).ToList(),
        Removals = Removals.Select(key => new PackRemoval(key, 0, 0)).ToList(),
    };
}

public sealed partial class PackDraft
{
    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[A-Za-z0-9_]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    private readonly SortedDictionary<string, List<PackIdRange>> _claims = new(StringComparer.Ordinal);
    private readonly List<PackRowLike> _rowLikes = [];
    private IReadOnlyList<PackMapGeometry> _geometry = [];
    private IReadOnlyList<PackFile> _files = [];

    public PackDraft(string id, string name)
    {
        Id = id;
        Name = name;
    }

    public string Id { get; set; }

    public string Name { get; set; }

    public int Version { get; set; } = 1;

    public string Author { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public List<DraftTable> Tables { get; } = [];

    public IReadOnlyDictionary<string, List<PackIdRange>> Claims => _claims;

    public IReadOnlyList<PackRowLike> RowLikes => _rowLikes;

    public int GeometryMaps => _geometry.Count;

    public int FileCount => _files.Count;

    public IReadOnlyList<PackFile> Files => _files;

    public void SetFiles(IReadOnlyList<PackFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        _files = files.ToList();
    }

    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    public static bool IsValidName(string? name) => name is not null && NamePattern().IsMatch(name);

    public static PackDraft From(ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var draft = new PackDraft(pack.Id, pack.Name)
        {
            Version = pack.Version,
            Author = pack.Author,
            Description = pack.Description,
            _geometry = pack.Geometry,
            _files = pack.Files,
        };
        foreach (var (table, ranges) in pack.Claims) draft._claims[table] = [.. ranges];
        foreach (var table in pack.Tables)
        {
            var copy = new DraftTable(table.Name, table.Like);
            copy.Rows.AddRange(table.Rows.Select(DraftRow.From));
            copy.Overrides.AddRange(table.Overrides.Select(DraftRow.From));
            copy.Removals.AddRange(table.Removals.Select(removal => removal.Key));
            draft.Tables.Add(copy);
        }

        draft._rowLikes.AddRange(pack.RowLikes.Select(like => new PackRowLike(like.Target, like.Source, 0, 0)));
        return draft;
    }

    public ContentPack ToPack(string sourcePath = "") => new(
        Id,
        Name,
        Version,
        Author,
        Description,
        _claims.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<PackIdRange>)pair.Value.OrderBy(range => range.From).ToList(), StringComparer.Ordinal),
        Tables.Select(table => table.ToTable()).ToList(),
        _rowLikes.ToList(),
        _geometry,
        _files,
        sourcePath);

    public string ToJson() => PackWriter.Write(ToPack());

    public DraftTable? Table(string name) => Tables.Find(table => string.Equals(table.Name, name, StringComparison.Ordinal));

    public DraftTable AddTable(string name, string? like)
    {
        if (!NamePattern().IsMatch(name)) throw new ArgumentException(name, nameof(name));
        if (Table(name) is { } existing) return existing;
        var table = new DraftTable(name, like);
        Tables.Add(table);
        return table;
    }

    public bool RemoveTable(string name)
    {
        var removed = Tables.RemoveAll(table => string.Equals(table.Name, name, StringComparison.Ordinal)) > 0;
        if (removed) _rowLikes.RemoveAll(like => like.Target.StartsWith(name + ":", StringComparison.Ordinal));
        return removed;
    }

    public DraftRow AddRow(string table, string? keyColumn = null, string? key = null)
    {
        var target = Table(table) ?? throw new ArgumentException(table, nameof(table));
        var row = new DraftRow();
        if (keyColumn is not null && key is not null) row.Set(keyColumn, key);
        target.Rows.Add(row);
        return row;
    }

    public void RemoveRow(string table, DraftRow row)
    {
        var target = Table(table) ?? throw new ArgumentException(table, nameof(table));
        if (!target.Rows.Remove(row)) return;
        if (target.Rows.Count == 0 && target.Overrides.Count == 0 && target.Removals.Count == 0 && target.Like is null) Tables.Remove(target);
    }

    public void SetRowLike(string table, string key, string? source)
    {
        var target = table + ":" + key;
        _rowLikes.RemoveAll(like => string.Equals(like.Target, target, StringComparison.Ordinal));
        if (!string.IsNullOrEmpty(source)) _rowLikes.Add(new PackRowLike(target, source, 0, 0));
    }

    public string? RowLikeOf(string table, string key) =>
        _rowLikes.FirstOrDefault(like => string.Equals(like.Target, table + ":" + key, StringComparison.Ordinal))?.Source;

    public void AddClaim(string table, PackIdRange range)
    {
        if (!_claims.TryGetValue(table, out var list)) _claims[table] = list = [];
        if (!list.Contains(range)) list.Add(range);
    }

    public bool RemoveClaim(string table, PackIdRange range)
    {
        if (!_claims.TryGetValue(table, out var list)) return false;
        var removed = list.Remove(range);
        if (list.Count == 0) _claims.Remove(table);
        return removed;
    }

    public IReadOnlyList<PackIdRange> ClaimsOf(string table) => _claims.TryGetValue(table, out var list) ? list : [];
}
