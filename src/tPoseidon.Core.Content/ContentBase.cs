using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using tPoseidon.Core.DataCatalog.Store;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed record ContentField(string Name, bool IsKey, string DataType)
{
    public bool IsText => string.Equals(DataType, "String", StringComparison.OrdinalIgnoreCase);

    public bool IsReal => string.Equals(DataType, "float", StringComparison.OrdinalIgnoreCase);

    public bool IsFree => IsText || string.Equals(DataType, "Time", StringComparison.OrdinalIgnoreCase);
}

public sealed record ContentTableInfo(string Name, int InfoId, IReadOnlyList<ContentField> Fields)
{
    public IReadOnlyList<ContentField> KeyFields => Fields.Where(field => field.IsKey).ToList();

    public ContentField? Find(string column) => Fields.FirstOrDefault(field => string.Equals(field.Name, column, StringComparison.Ordinal));
}

public sealed class ContentBase
{
    private readonly ConcurrentDictionary<string, ContentTableInfo?> _infos = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string Table, string Column), KeyIndex> _keys = new();

    private readonly ConcurrentDictionary<string, HashSet<string>> _rowKeys = new(StringComparer.Ordinal);

    private ContentBase(byte[] xml, TableStore store)
    {
        Xml = xml;
        Store = store;
    }

    public byte[] Xml { get; }

    public TableStore Store { get; }

    public static ContentBase FromXml(byte[] xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var data = TableStore.Build(xml, StoreOpener.SchemaNumber);
        return new ContentBase(xml, TableStore.Load(data, StoreOpener.SchemaNumber));
    }

    public bool HasTable(string name) => Store.TryFind(name, out _);

    public int RowCount(string name) => Store.TryFind(name, out var table) ? table.RowCount : 0;

    public ContentTableInfo? Table(string name)
    {
        return _infos.GetOrAdd(name, key => LibConfigTableIndex.Of(Xml).TryFind(key, out var span) ? ReadInfo(key, Xml.AsSpan(span.Start, span.Length)) : null);
    }

    public IReadOnlySet<string> KeyValues(string table, string column) => Index(table, column).Values;

    public IReadOnlySet<string> RowKeys(ContentTableInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var column = info.KeyFields[0].Name;
        if (ContentRowKeys.SecondColumn(info) is not { } second) return KeyValues(info.Name, column);
        return _rowKeys.GetOrAdd(info.Name, name =>
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (Store.TryFind(name, out var table))
            {
                Store.ForEachRow(table, row =>
                {
                    if (row.TryGetValue(column, out var value)) keys.Add(ContentRowKeys.Join(value, row.TryGetValue(second, out var region) ? region : null));
                });
            }

            return keys;
        });
    }

    public bool KeysAreUnique(string table, string column) => Index(table, column).Unique;

    public bool TryGetRow(string table, string keyColumn, string key, out IReadOnlyDictionary<string, string> row)
    {
        row = new Dictionary<string, string>();
        if (!Store.TryFind(table, out var storeTable)) return false;
        Dictionary<string, string>? found = null;
        Store.ForEachRow(storeTable, current =>
        {
            if (found is not null) return;
            if (current.TryGetValue(keyColumn, out var value) && string.Equals(value.Trim(), key, StringComparison.Ordinal))
            {
                found = current.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            }
        });
        if (found is null) return false;
        row = found;
        return true;
    }

    private KeyIndex Index(string table, string column)
    {
        if (_keys.TryGetValue((table, column), out var cached)) return cached;
        var values = new HashSet<string>(StringComparer.Ordinal);
        var unique = true;
        if (Store.TryFind(table, out var storeTable))
        {
            Store.ForEachRow(storeTable, row =>
            {
                if (!row.TryGetValue(column, out var value)) return;
                if (!values.Add(value.Trim())) unique = false;
            });
        }

        var index = new KeyIndex(values, unique);
        _keys[(table, column)] = index;
        return index;
    }

    private static ContentTableInfo ReadInfo(string name, ReadOnlySpan<byte> table)
    {
        var rowStart = table.IndexOf("<ROW>"u8);
        var header = Encoding.UTF8.GetString(rowStart < 0 ? table : table[..rowStart]);
        var infoId = 0;
        var firstLine = header.Split('\n', 2)[0];
        if (LibConfigXmlStyle.Attribute(firstLine, "TableInfoID") is { } id) int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out infoId);
        var fields = new List<ContentField>();
        foreach (var line in header.Split('\n'))
        {
            if (!line.Contains("<FIELDINFO", StringComparison.Ordinal)) continue;
            var fieldName = LibConfigXmlStyle.Attribute(line, "Name");
            if (fieldName is null) continue;
            fields.Add(new ContentField(fieldName, LibConfigXmlStyle.Attribute(line, "IsKey") == "1", LibConfigXmlStyle.Attribute(line, "DataType") ?? "String"));
        }

        return new ContentTableInfo(name, infoId, fields);
    }

    private sealed record KeyIndex(HashSet<string> Values, bool Unique);
}
