using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Translator;

public sealed class TextColumns
{
    private readonly Dictionary<string, HashSet<string>> _byTable = new(StringComparer.Ordinal);

    public int Count { get; private set; }

    public IEnumerable<string> Tables => _byTable.Keys;

    public bool Add(string table, string field)
    {
        if (!_byTable.TryGetValue(table, out var fields))
        {
            fields = new HashSet<string>(StringComparer.Ordinal);
            _byTable[table] = fields;
        }

        if (!fields.Add(field))
        {
            return false;
        }

        Count++;
        return true;
    }

    public bool Contains(string table, string field) => _byTable.TryGetValue(table, out var fields) && fields.Contains(field);

    public bool HasTable(string table) => _byTable.ContainsKey(table);
}

public sealed record TransformOptions(ClientLanguage Language, TranslationPack Primary, TranslationPack Fallback)
{
    public bool CjkAllowed => Language.CodePage is 932 or 936 or 949 or 950;
}

public sealed record TransformResult(byte[] Index, string XmlSha256, int Tables, long XmlBytes);

internal delegate void LineSink(ReadOnlySpan<byte> line);

internal delegate void RowSink(ReadOnlySpan<byte> xml, List<(int Start, int Length)> rowLines);

public sealed class LibConfigTextTransformer
{
    private readonly TextColumns _columns;
    private readonly TransformOptions _options;
    private readonly TranslationReport _report;
    private readonly CodePageMapper _mapper;
    private readonly Dictionary<string, (string? Text, TextLayer Layer)> _resolved = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _occurrences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (bool Key, string Type)> _fields = new(StringComparer.Ordinal);
    private readonly List<string> _fieldOrder = [];
    private string _table = string.Empty;
    private int _occurrence;
    private bool? _keyedTable;
    private HashSet<string> _seenKeys = [];

    public LibConfigTextTransformer(TextColumns columns, TransformOptions options, TranslationReport report)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(report);
        _columns = columns;
        _options = options;
        _report = report;
        _mapper = new CodePageMapper(options.Language.CodePage);
    }

    private static readonly HashSet<string> TypedKeyColumns = new(StringComparer.Ordinal) { "Emoticon.Korean", "Emoticon.Korean2" };

    internal static bool KeyColumnOpen(string table, string column, Dictionary<string, (bool Key, string Type)> fields)
    {
        if (TypedKeyColumns.Contains(table + "." + column))
        {
            return false;
        }

        foreach (var field in fields.Values)
        {
            if (field.Key && field.Type != "String")
            {
                return true;
            }
        }

        return false;
    }

    public static TextColumns FindTextColumns(ReadOnlySpan<byte> xml)
    {
        var columns = new TextColumns();
        var fields = new Dictionary<string, (bool Key, string Type)>(StringComparer.Ordinal);
        var table = string.Empty;
        var position = 0;
        while (position < xml.Length)
        {
            var line = LibConfigLines.Next(xml, ref position);
            if (line.Length < 4)
            {
                continue;
            }

            var probe = line;
            var skip = 0;
            while (skip < probe.Length && probe[skip] is (byte)'\t' or (byte)' ')
            {
                skip++;
            }

            if (skip + 1 >= probe.Length || probe[skip] != (byte)'<')
            {
                continue;
            }

            if (probe[skip + 1] == (byte)'/' || probe[skip..].StartsWith("<ROW>"u8))
            {
                continue;
            }

            if (skip == 3 && !TextRules.HasHangulBytes(line))
            {
                continue;
            }

            var parsed = LibConfigLines.Parse(line);
            switch (parsed.Kind)
            {
                case LineKind.Table:
                    table = parsed.Name;
                    fields.Clear();
                    break;
                case LineKind.Field:
                    fields[parsed.Name] = (parsed.IsKey, parsed.DataType);
                    break;
                case LineKind.Cell:
                    if (fields.TryGetValue(parsed.Name, out var info) && info.Type == "String" && (!info.Key || KeyColumnOpen(table, parsed.Name, fields)) && parsed.Cdata && TextRules.HasHangulBytes(line.Slice(parsed.ValueStart, parsed.ValueLength)))
                    {
                        columns.Add(table, parsed.Name);
                    }

                    break;
            }
        }

        return columns;
    }

    public TransformResult Transform(ReadOnlySpan<byte> xml, Stream dat, Action<double>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(dat);
        var encoder = new LibConfigStreamEncoder(dat);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var stopwatch = Stopwatch.StartNew();
        Reset();
        Walk(
            xml,
            line => Emit(line, encoder, hash),
            (document, rowLines) => FlushRow(document, rowLines, encoder, hash),
            progress);
        var index = encoder.Finish();
        _report.TextColumns = _columns.Count;
        _report.MergeCharacters(_mapper);
        _report.Seconds["transform"] = stopwatch.Elapsed.TotalSeconds;
        return new TransformResult(index, Convert.ToHexString(hash.GetHashAndReset()), encoder.Tables, xml.Length);
    }

    private static void Emit(ReadOnlySpan<byte> line, LibConfigStreamEncoder encoder, IncrementalHash hash)
    {
        hash.AppendData(line);
        encoder.WriteLine(line);
    }

    private void Reset()
    {
        _occurrences.Clear();
        _fields.Clear();
        _fieldOrder.Clear();
        _table = string.Empty;
        _occurrence = 0;
        _keyedTable = null;
        _seenKeys = [];
        _report.Tables = 0;
    }

    private void Walk(ReadOnlySpan<byte> xml, LineSink other, RowSink row, Action<double>? progress)
    {
        var rowLines = new List<(int Start, int Length)>();
        var inRow = false;
        var position = 0;
        var lastReport = 0;
        while (position < xml.Length)
        {
            var start = position;
            var line = LibConfigLines.Next(xml, ref position);
            if (inRow)
            {
                rowLines.Add((start, line.Length));
                if (line.Length >= 6 && LibConfigLines.Parse(line).Kind == LineKind.RowEnd)
                {
                    inRow = false;
                    row(xml, rowLines);
                    rowLines.Clear();
                }

                continue;
            }

            var parsed = LibConfigLines.Parse(line);
            switch (parsed.Kind)
            {
                case LineKind.Table:
                    _table = parsed.Name;
                    _occurrence = _occurrences[_table] = _occurrences.GetValueOrDefault(_table) + 1;
                    _fields.Clear();
                    _fieldOrder.Clear();
                    _keyedTable = null;
                    _seenKeys = [];
                    _report.Tables++;
                    break;
                case LineKind.Field:
                    _fields[parsed.Name] = (parsed.IsKey, parsed.DataType);
                    _fieldOrder.Add(parsed.Name);
                    break;
                case LineKind.RowStart:
                    inRow = true;
                    rowLines.Add((start, line.Length));
                    continue;
            }

            other(line);
            if (progress is not null && position - lastReport > xml.Length / 100)
            {
                lastReport = position;
                progress((double)position / xml.Length);
            }
        }

        foreach (var (start, length) in rowLines)
        {
            other(xml.Slice(start, length));
        }
    }

    private List<(int Line, XmlLine Parsed)> TextCells(ReadOnlySpan<byte> xml, List<(int Start, int Length)> rowLines)
    {
        var cells = new List<(int Line, XmlLine Parsed)>();
        if (!_columns.HasTable(_table))
        {
            return cells;
        }

        for (var i = 0; i < rowLines.Count; i++)
        {
            var line = xml.Slice(rowLines[i].Start, rowLines[i].Length);
            if (!TextRules.HasHangulBytes(line))
            {
                continue;
            }

            var parsed = LibConfigLines.Parse(line);
            if (parsed.Kind != LineKind.Cell || !_fields.TryGetValue(parsed.Name, out var info) || info.Type != "String" || info.Key && !KeyColumnOpen(_table, parsed.Name, _fields) || !_columns.Contains(_table, parsed.Name) || !TextRules.HasHangulBytes(line.Slice(parsed.ValueStart, parsed.ValueLength)))
            {
                continue;
            }

            if (!parsed.Cdata)
            {
                _report.SkippedCells++;
                continue;
            }

            cells.Add((i, parsed));
        }

        return cells;
    }

    private void FlushRow(ReadOnlySpan<byte> xml, List<(int Start, int Length)> rowLines, LibConfigStreamEncoder encoder, IncrementalHash hash)
    {
        var cells = TextCells(xml, rowLines);
        var keyed = IsKeyedTable();
        if (cells.Count == 0 && !keyed)
        {
            foreach (var (start, length) in rowLines)
            {
                Emit(xml.Slice(start, length), encoder, hash);
            }

            return;
        }

        var commandWord = CommandWordOf(xml, rowLines);
        var planned = new List<(int Line, XmlLine Parsed, string Korean, string? Text, TextLayer Layer)>();
        foreach (var (lineIndex, parsed) in cells)
        {
            var line = xml.Slice(rowLines[lineIndex].Start, rowLines[lineIndex].Length);
            var korean = Encoding.UTF8.GetString(LibConfigLines.CdataBody(line, parsed));
            var (text, layer) = commandWord is not null && parsed.Name == CommandWords.TextColumn ? (commandWord, TextLayer.Shipped) : Resolve(korean);
            planned.Add((lineIndex, parsed, korean, text, layer));
        }

        if (keyed)
        {
            KeepKeysUnique(xml, rowLines, planned);
        }

        var replacements = new Dictionary<int, byte[]>();
        foreach (var (lineIndex, parsed, korean, text, layer) in planned)
        {
            _report.KoreanCells++;
            _report.Count(layer);
            if (text is null)
            {
                _report.NoteUntranslated(korean, _table + "." + parsed.Name);
                continue;
            }

            var line = xml.Slice(rowLines[lineIndex].Start, rowLines[lineIndex].Length);
            replacements[lineIndex] = LibConfigLines.Cell(line, parsed, text);
        }

        for (var i = 0; i < rowLines.Count; i++)
        {
            Emit(replacements.TryGetValue(i, out var replaced) ? replaced : xml.Slice(rowLines[i].Start, rowLines[i].Length), encoder, hash);
        }
    }

    private bool IsKeyedTable()
    {
        _keyedTable ??= _columns.HasTable(_table) && _fields.Any(field => field.Value.Key && field.Value.Type == "String" && _columns.Contains(_table, field.Key) && KeyColumnOpen(_table, field.Key, _fields));
        return _keyedTable.Value;
    }

    private void KeepKeysUnique(ReadOnlySpan<byte> xml, List<(int Start, int Length)> rowLines, List<(int Line, XmlLine Parsed, string Korean, string? Text, TextLayer Layer)> planned)
    {
        var translated = KeyTuple(xml, rowLines, planned);
        if (!_seenKeys.Add(translated))
        {
            for (var i = 0; i < planned.Count; i++)
            {
                if (_fields.TryGetValue(planned[i].Parsed.Name, out var info) && info.Key && planned[i].Text is not null)
                {
                    planned[i] = planned[i] with { Text = null, Layer = TextLayer.Untranslated };
                }
            }

            _seenKeys.Add(KeyTuple(xml, rowLines, planned));
        }
    }

    private string KeyTuple(ReadOnlySpan<byte> xml, List<(int Start, int Length)> rowLines, List<(int Line, XmlLine Parsed, string Korean, string? Text, TextLayer Layer)> planned)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < rowLines.Count; i++)
        {
            var line = xml.Slice(rowLines[i].Start, rowLines[i].Length);
            var parsed = LibConfigLines.Parse(line);
            if (parsed.Kind != LineKind.Cell || !_fields.TryGetValue(parsed.Name, out var info) || !info.Key)
            {
                continue;
            }

            var value = LibConfigLines.Decode(line, parsed);
            foreach (var item in planned)
            {
                if (item.Line == i && item.Text is not null)
                {
                    value = item.Text;
                }
            }

            builder.Append(parsed.Name).Append('=').Append(value).Append('\u0001');
        }

        return builder.ToString();
    }

    private string? CommandWordOf(ReadOnlySpan<byte> xml, List<(int Start, int Length)> rowLines)
    {
        if (_options.Language.IsKorean || !CommandWords.IsTable(_table))
        {
            return null;
        }

        foreach (var (start, length) in rowLines)
        {
            var line = xml.Slice(start, length);
            var parsed = LibConfigLines.Parse(line);
            if (parsed.Kind == LineKind.Cell && parsed.Name == CommandWords.KeyColumn)
            {
                return CommandWords.Find(_table, LibConfigLines.Decode(line, parsed));
            }
        }

        return null;
    }

    private (string? Text, TextLayer Layer) Resolve(string korean)
    {
        if (_resolved.TryGetValue(korean, out var known))
        {
            return known;
        }

        var result = ResolveFresh(korean);
        _resolved[korean] = result;
        return result;
    }

    public (string? Text, TextLayer Layer) Lookup(string korean)
    {
        foreach (var (pack, layer) in new[] { (_options.Primary, TextLayer.Shipped), (_options.Fallback, TextLayer.English) })
        {
            if (pack.Find(korean) is { } found && TextRules.Shipped(korean, found) is { } shipped)
            {
                return (shipped, layer);
            }
        }

        return (null, TextLayer.Untranslated);
    }

    public string? ImageLine(string korean)
    {
        foreach (var pack in new[] { _options.Primary, _options.Fallback })
        {
            if (pack.FindImage(korean) is { } found && TextRules.Shipped(korean, found) is { } shipped)
            {
                return shipped;
            }
        }

        return null;
    }

    private (string? Text, TextLayer Layer) ResolveFresh(string korean)
    {
        foreach (var (pack, layer) in new[] { (_options.Primary, TextLayer.Shipped), (_options.Fallback, TextLayer.English) })
        {
            var found = pack.Find(korean);
            if (found is null)
            {
                continue;
            }

            var shipped = TextRules.Shipped(korean, found);
            if (shipped is not null)
            {
                return (_mapper.Map(shipped), layer);
            }

            _report.ShippedRejected["unusable"] = _report.ShippedRejected.GetValueOrDefault("unusable") + 1;
        }

        return (null, TextLayer.Untranslated);
    }
}
