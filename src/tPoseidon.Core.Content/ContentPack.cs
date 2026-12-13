namespace tPoseidon.Core.Content;

public readonly record struct PackIdRange(long From, long To)
{
    public bool Contains(long value) => value >= From && value <= To;

    public bool Overlaps(PackIdRange other) => From <= other.To && other.From <= To;
}

public sealed record PackRow(int Line, int Column, IReadOnlyList<PackCell> Cells)
{
    public string? ValueOf(string column) => Cells.FirstOrDefault(cell => string.Equals(cell.Column, column, StringComparison.Ordinal))?.Value;
}

public sealed record PackCell(string Column, string Value, int Line, int ColumnPosition);

public sealed record PackRemoval(string Key, int Line, int Column);

public sealed record PackTable(string Name, string? Like, IReadOnlyList<PackRow> Rows, int Line, int Column)
{
    public IReadOnlyList<PackRow> Overrides { get; init; } = [];

    public IReadOnlyList<PackRemoval> Removals { get; init; } = [];
}

public sealed record PackPoint(int Id, int Type, int Param, int X, int Y, int Line, int Column);

public sealed record PackRegion(int Id, int Type, int Param, int X1, int Y1, int X2, int Y2, int Line, int Column);

public sealed record PackPointRemoval(int Id, int? Type)
{
    public bool Matches(int id, int type) => Id == id && (Type is null || Type == type);
}

public sealed record PackMapGeometry(int MapId, IReadOnlyList<PackPoint> Points, IReadOnlyList<PackRegion> Regions, IReadOnlyList<PackPointRemoval> RemovePoints, int Line, int Column)
{
    public IReadOnlyList<int> RemoveRegions { get; init; } = [];
}

public sealed record PackFile(string Path, long Size, string Sha256, int Line, int Column);

public sealed record PackRowLike(string Target, string Source, int Line, int Column);

public sealed record ContentPack(
    string Id,
    string Name,
    int Version,
    string Author,
    string Description,
    IReadOnlyDictionary<string, IReadOnlyList<PackIdRange>> Claims,
    IReadOnlyList<PackTable> Tables,
    IReadOnlyList<PackRowLike> RowLikes,
    IReadOnlyList<PackMapGeometry> Geometry,
    IReadOnlyList<PackFile> Files,
    string SourcePath)
{
    public int RowCount => Tables.Sum(table => table.Rows.Count);
}
