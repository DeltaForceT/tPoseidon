using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public static class GamePackRows
{
    public const string PackId = "game-pack";

    public static OverridePack Read(string libConfigPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(libConfigPath);
        var path = OverridePack.PathBeside(libConfigPath, OverridePack.FileName);
        return File.Exists(path) ? OverridePack.Load(path) : new OverridePack();
    }

    public static byte[] Merge(byte[] xml, OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(pack);
        if (!pack.Enabled || pack.Count == 0)
        {
            return xml;
        }

        var current = ContentBase.FromXml(xml);
        var cells = pack.Cells.Where(cell => cell.Field != ItemCashRewards.Field && (ContentIds.ItemTables.Contains(cell.Table, StringComparer.Ordinal) || pack.IsAdded(cell.Table, cell.Row))).GroupBy(cell => cell.Table, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.GroupBy(cell => cell.Row, StringComparer.Ordinal).ToDictionary(row => row.Key, row => row.ToDictionary(cell => cell.Field, cell => cell.Value, StringComparer.Ordinal), StringComparer.Ordinal), StringComparer.Ordinal);
        var tables = new List<ClientRowTable>();
        var likes = new List<ClientRowLike>();
        foreach (var name in pack.AddedRows.Select(row => row.Table).Concat(cells.Keys).Distinct(StringComparer.Ordinal))
        {
            if (current.Table(name)?.KeyFields is not { Count: 1 } keys)
            {
                continue;
            }

            var key = keys[0].Name;
            var added = pack.AddedIn(name);
            var rows = new List<IReadOnlyDictionary<string, string>>();
            foreach (var row in added)
            {
                var values = new Dictionary<string, string>(StringComparer.Ordinal) { [key] = row.Key };
                if (cells.TryGetValue(name, out var edits) && edits.TryGetValue(row.Key, out var fields))
                {
                    foreach (var (field, value) in fields)
                    {
                        values[field] = value;
                    }
                }

                rows.Add(values);
                likes.Add(new ClientRowLike(PackId, name + ":" + row.Key, name + ":" + row.Like));
            }

            var changes = new List<IReadOnlyDictionary<string, string>>();
            if (cells.TryGetValue(name, out var all))
            {
                foreach (var (row, fields) in all.Where(pair => !pack.IsAdded(name, pair.Key)))
                {
                    var values = new Dictionary<string, string>(fields, StringComparer.Ordinal) { [key] = row };
                    changes.Add(values);
                }
            }

            if (rows.Count > 0 || changes.Count > 0)
            {
                tables.Add(new ClientRowTable(PackId, name, null, rows) { Overrides = changes });
            }
        }

        if (tables.Count == 0)
        {
            return xml;
        }

        var file = new ClientRowsFile(ContentRelease.CurrentSchema, [new ContentPackEntry(PackId, 1)], tables, likes);
        return ClientRowsMerger.Merge(xml, file).Xml;
    }

    public static byte[] Merge(byte[] xml, string libConfigPath) => Merge(xml, Read(libConfigPath));
}
