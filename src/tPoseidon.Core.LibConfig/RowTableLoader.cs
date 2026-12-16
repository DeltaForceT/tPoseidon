using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public static class RowTableLoader
{
    public const string FlagType = "bool";

    public static IReadOnlyList<RowTableData> FromLibConfig(IEnumerable<RowKind> kinds, LibConfigXmlReader baseline, LibConfigXmlReader? extended = null)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(baseline);
        var raw = (extended ?? baseline).WithItemOverrides(PackOverrides.None);
        var plain = extended is null ? null : baseline.WithItemOverrides(PackOverrides.None);
        var loaded = new List<RowTableData>();
        foreach (var kind in kinds)
        {
            var columns = raw.LoadTableFields(kind.Table).Select(field => new CellColumn(field.Name, string.Equals(field.DataType, FlagType, StringComparison.OrdinalIgnoreCase) ? "INT" : field.DataType, field.IsKey)).ToList();
            if (columns.Count == 0)
            {
                continue;
            }

            var rows = raw.LoadRawRows(kind.Table);
            var external = new HashSet<int>();
            if (plain is not null)
            {
                var own = KeysOf(plain.LoadRawRows(kind.Table), kind.KeyField);
                external.UnionWith(KeysOf(rows, kind.KeyField).Where(id => !own.Contains(id)));
            }

            loaded.Add(new RowTableData(kind, columns, rows, external));
        }

        return loaded;
    }

    public static HashSet<int> KeysOf(IEnumerable<IReadOnlyDictionary<string, string>> rows, string keyField)
    {
        var keys = new HashSet<int>();
        foreach (var row in rows)
        {
            if (row.TryGetValue(keyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                keys.Add(id);
            }
        }

        return keys;
    }
}
