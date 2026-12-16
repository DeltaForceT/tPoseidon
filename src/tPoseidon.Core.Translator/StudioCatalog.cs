using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Translator;

public sealed record StudioLocation(string Table, string Column, string Key)
{
    public string Name => Table + "." + Column;
}

public sealed class StudioSource
{
    public const int MaxLocations = 12;

    public StudioSource(string korean)
    {
        Korean = korean;
    }

    public string Korean { get; }

    public int Count { get; internal set; }

    public bool FixedBuffer { get; set; }

    public List<StudioLocation> Where { get; } = [];
}

public sealed class StudioCatalog
{
    public const string WindowTableSuffix = "UIParams";
    public const string FixedBufferTable = "EvilReportUIParams";

    private readonly Dictionary<string, StudioSource> _byKorean;
    private readonly Dictionary<(string Table, string Key), string> _cells;

    public StudioCatalog(IEnumerable<StudioSource> sources, Dictionary<(string Table, string Key), string>? cells = null)
    {
        _cells = cells ?? [];
        _byKorean = new Dictionary<string, StudioSource>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            _byKorean[source.Korean] = source;
        }
    }

    public IReadOnlyCollection<StudioSource> Sources => _byKorean.Values;

    public int Count => _byKorean.Count;

    public static StudioCatalog Empty { get; } = new([]);

    public string? KoreanAt(string table, string key) => _cells.GetValueOrDefault((table, key));

    public IEnumerable<(string Key, string Korean)> TableCells(string table) => _cells.Where(pair => pair.Key.Table == table).Select(pair => (pair.Key.Key, pair.Value));

    public StudioSource? Find(string korean) => _byKorean.GetValueOrDefault(korean);

    public static StudioCatalog Load(string clientFolder, Action<double>? progress = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        var source = KrSourceCheck.Verify(Path.GetFullPath(clientFolder));
        return Scan(LibConfigDatDecryptor.DecryptFile(source.ReadPath), progress);
    }

    public static StudioCatalog Scan(ReadOnlySpan<byte> xml, Action<double>? progress = null)
    {
        var columns = LibConfigTextTransformer.FindTextColumns(xml);
        var found = new Dictionary<string, StudioSource>(StringComparer.Ordinal);
        var fields = new Dictionary<string, bool>(StringComparer.Ordinal);
        var cells = new List<(string Name, string Value, bool Cdata)>();
        var located = new Dictionary<(string Table, string Key), string>();
        var table = string.Empty;
        var inRow = false;
        var position = 0;
        var lastReport = 0;
        while (position < xml.Length)
        {
            var line = LibConfigLines.Next(xml, ref position);
            if (progress is not null && position - lastReport > xml.Length / 100)
            {
                lastReport = position;
                progress((double)position / xml.Length);
            }

            if (inRow)
            {
                var parsed = LibConfigLines.Parse(line);
                if (parsed.Kind == LineKind.RowEnd)
                {
                    inRow = false;
                    Collect(found, located, columns, fields, table, cells);
                    cells.Clear();
                }
                else if (parsed.Kind == LineKind.Cell)
                {
                    cells.Add((parsed.Name, LibConfigLines.Decode(line, parsed), parsed.Cdata));
                }

                continue;
            }

            var head = LibConfigLines.Parse(line);
            switch (head.Kind)
            {
                case LineKind.Table:
                    table = head.Name;
                    fields.Clear();
                    break;
                case LineKind.Field:
                    fields[head.Name] = head.IsKey;
                    break;
                case LineKind.RowStart:
                    inRow = columns.HasTable(table);
                    break;
            }
        }

        return new StudioCatalog(found.Values, located);
    }

    private static void Collect(Dictionary<string, StudioSource> found, Dictionary<(string Table, string Key), string> located, TextColumns columns, Dictionary<string, bool> fields, string table, List<(string Name, string Value, bool Cdata)> cells)
    {
        string? key = null;
        foreach (var (name, value, _) in cells)
        {
            if (fields.TryGetValue(name, out var isKey) && isKey)
            {
                key = key is null ? value : key + "/" + value;
            }
        }

        foreach (var (name, value, cdata) in cells)
        {
            if (!cdata || !columns.Contains(table, name) || !TextRules.HasHangul(value))
            {
                continue;
            }

            if (!found.TryGetValue(value, out var source))
            {
                source = new StudioSource(value);
                found[value] = source;
            }

            if (key is not null && table.EndsWith(WindowTableSuffix, StringComparison.Ordinal))
            {
                located[(table, key)] = value;
            }

            source.FixedBuffer |= string.Equals(table, FixedBufferTable, StringComparison.Ordinal);
            source.Count++;
            if (source.Where.Count < StudioSource.MaxLocations)
            {
                source.Where.Add(new StudioLocation(table, name, key ?? string.Empty));
            }
        }
    }
}
