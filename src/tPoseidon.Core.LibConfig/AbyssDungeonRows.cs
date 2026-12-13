using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace tPoseidon.Core.LibConfig;

public sealed record AbyssRefDrop(string Column, string Value, string? CountColumn);

public sealed record AbyssRowRule(string Table, string? KeyField, IReadOnlyList<string>? Keys, IReadOnlyList<string>? ExcludeKeys = null, IReadOnlyList<AbyssRefDrop>? Drops = null);

public sealed record AbyssMergeReport(int TablesAdded, int RowsAdded, int MapsSkipped, IReadOnlyList<string> Notes);

public static class AbyssDungeonRows
{
    public const string MapTable = "MapInfoEx";
    public const string MapFileField = "FileName";
    public const int FingerprintLength = 8;

    private static readonly string[] TableNameColumns =
    [
        "MonsterTable", "BossMonsterTable", "ItemTable", "ShopTable", "NpcTable", "SkillShopTable", "MonsterTactics",
    ];

    private static readonly int[] MapIds = [450, 451, 452, 463, 464, 465, 467, 468, 469, 470, 471, 472, 473];

    private static readonly int[] ItemIds = [437144, 437145, 437146, 437147, 437148, 437149, 437150, 437151, 437152, 437154, 437155, 437161, 437162];

    private static readonly int[] QuestIds = [4856, 4857, 4858, 4859, 4860, 4861, 4862, 4863, 4864, 4865, 4866];

    private static readonly int[] MonsterIds = [3345, 3346, 3347, 3348];

    private static readonly int[] DropIds = [1437, 1438, 1439, 1440];

    public static IReadOnlyList<string> MapFiles { get; } =
    [
        "map_dg21a.md3", "map_dg21b.md3", "map_dg21c.md3", "map_dg21d.md3", "map_dg21e.md3", "map_dg21f.md3", "map_dg21h.md3",
        "map_dg21i.md3", "map_dg21j.md3", "map_dg21k.md3", "map_dg21l.md3", "map_dg21m.md3", "map_dg21n.md3",
    ];

    public static IReadOnlyList<int> LeftOutDestinations { get; } = [466];

    public static IReadOnlyList<int> DungeonMapIds => MapIds;

    public static bool KeepsPortal(int sourceMapId, int destinationMapId) =>
        !(Array.IndexOf(MapIds, sourceMapId) >= 0 && LeftOutDestinations.Contains(destinationMapId));

    public static IReadOnlyList<AbyssRowRule> Rules { get; } = BuildRules();

    private static List<AbyssRowRule> BuildRules()
    {
        var rules = new List<AbyssRowRule>
        {
            new("Mon_Abyss_Dungeon", null, null),
            new("Mon_Abyss_Dungeon1", null, null),
            new("Mon_Abyss_Dungeon2", null, null),
            new("MonsterParamEx2", "ID", Keys(MonsterIds)),
            new("CharacterInfo", "ID", Keys([.. MonsterIds, 1448])),
            new("MonItemDropInfo", "ID", Keys(DropIds)),
            new("ItemParam2", "ID", Keys(ItemIds)),
            new("MapItem_All", "Id", Keys(MapIds)),
            new("R_MapItem_Abyss_Dungeon", "ItemID", null, ["620112", "620114", "630112", "630114"]),
        };
        for (var index = 1; index <= 5; index++) rules.Add(new($"NpcTalk_Abyss_{index}", null, null));
        for (var index = 1; index <= 8; index++) rules.Add(new($"NpcMsg_Abyss_{index}", null, null));
        rules.Add(new("Shop_Abyss_1", null, null));
        rules.Add(new("QuestInfo", "Id", Keys(QuestIds)));
        foreach (var quest in QuestIds)
        {
            var drops = quest == 4865 ? new List<AbyssRefDrop> { new("Item1", "490229", "Cnt1") } : null;
            rules.Add(new($"QuestResult_{quest}", null, null, null, drops));
        }

        rules.Add(new("MonsterQuestInfo", "Id", ["30007"]));
        rules.Add(new("MonsterQuestResult_30007", null, null));
        rules.Add(new(MapTable, "ID", Keys(MapIds)));
        return rules;
    }

    public static string Fingerprint { get; } = ComputeFingerprint();

    public static IReadOnlySet<string> TableNames { get; } = Rules.Select(rule => rule.Table).ToHashSet(StringComparer.Ordinal);

    public static string Tag(long extLength, long extTicks, Func<string, bool> mapFileExists)
    {
        ArgumentNullException.ThrowIfNull(mapFileExists);
        var builder = new StringBuilder();
        builder.Append(Fingerprint).Append('|').Append(extLength.ToString(CultureInfo.InvariantCulture)).Append('|').Append(extTicks.ToString(CultureInfo.InvariantCulture));
        foreach (var file in MapFiles) builder.Append('|').Append(mapFileExists(file) ? '1' : '0');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())))[..FingerprintLength].ToLowerInvariant();
    }

    public static (byte[] Xml, AbyssMergeReport Report) Merge(byte[] xml, ReadOnlySpan<byte> extFile, Func<string, bool> mapFileExists)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(mapFileExists);
        var texts = LibConfigExtFile.ReadTables(extFile, TableNames.Contains);
        var notes = new List<string>();
        var tablesAdded = 0;
        var rowsAdded = 0;
        var mapsSkipped = 0;
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in Rules)
        {
            if (!texts.TryGetValue(rule.Table, out var text))
            {
                notes.Add($"{rule.Table}: not in the extension file");
                continue;
            }

            var table = LibConfigExtTable.Parse(text, LibConfigExtFile.FileName);
            var rows = Select(table, rule);
            rows = Exclude(table, rows, rule, notes);
            rows = DropReferences(table, rows, rule, notes);
            if (rule.Table == MapTable)
            {
                rows = MapRows(table, rows, mapFileExists, name => added.Contains(name) || LibConfigXmlStyle.TableStart(xml, name) >= 0, notes, out mapsSkipped);
            }

            if (rows.Count == 0)
            {
                notes.Add($"{rule.Table}: no rows to add");
                continue;
            }

            try
            {
                if (LibConfigXmlStyle.TableStart(xml, rule.Table) < 0)
                {
                    var edit = LibConfigXmlTableAdder.AddMissingTables(xml, [table with { Rows = rows }]);
                    xml = edit.Xml;
                    tablesAdded += edit.Added;
                    rowsAdded += rows.Count;
                    added.Add(rule.Table);
                }
                else
                {
                    var keyField = rule.KeyField ?? table.Fields.First(field => field.IsKey).Name;
                    var patch = new LibConfigRowPatch(rule.Table, keyField, table.Fields.Select(field => field.Name).ToList(), rows);
                    var edit = LibConfigXmlRowEditor.AddMissingRows(xml, patch);
                    xml = edit.Xml;
                    rowsAdded += edit.Added;
                }
            }
            catch (InvalidDataException ex)
            {
                notes.Add($"{rule.Table}: skipped, {ex.Message}");
            }
        }

        return (xml, new AbyssMergeReport(tablesAdded, rowsAdded, mapsSkipped, notes));
    }

    private static IReadOnlyList<IReadOnlyList<string>> Exclude(
        LibConfigTableDefinition table,
        IReadOnlyList<IReadOnlyList<string>> rows,
        AbyssRowRule rule,
        List<string> notes)
    {
        if (rule.ExcludeKeys is null || rule.KeyField is null) return rows;
        var index = IndexOf(table, rule.KeyField);
        var excluded = rule.ExcludeKeys.ToHashSet(StringComparer.Ordinal);
        var kept = rows.Where(row => !excluded.Contains(row[index])).ToList();
        if (kept.Count != rows.Count) notes.Add($"{rule.Table}: {rows.Count - kept.Count} rows left out ({rule.KeyField} {string.Join(",", rule.ExcludeKeys)} are defined nowhere)");
        return kept;
    }

    private static IReadOnlyList<IReadOnlyList<string>> DropReferences(
        LibConfigTableDefinition table,
        IReadOnlyList<IReadOnlyList<string>> rows,
        AbyssRowRule rule,
        List<string> notes)
    {
        if (rule.Drops is null || rule.Drops.Count == 0) return rows;
        var result = new List<IReadOnlyList<string>>(rows.Count);
        foreach (var row in rows)
        {
            var copy = row.ToList();
            foreach (var drop in rule.Drops)
            {
                var column = IndexOf(table, drop.Column);
                if (copy[column] != drop.Value) continue;
                copy[column] = "0";
                if (drop.CountColumn is not null) copy[IndexOf(table, drop.CountColumn)] = "0";
                notes.Add($"{rule.Table}: reference {drop.Column} {drop.Value} dropped");
            }

            result.Add(copy);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<string>> Select(LibConfigTableDefinition table, AbyssRowRule rule)
    {
        if (rule.Keys is null || rule.KeyField is null) return table.Rows;
        var index = IndexOf(table, rule.KeyField);
        var keys = rule.Keys.ToHashSet(StringComparer.Ordinal);
        return table.Rows.Where(row => keys.Contains(row[index])).ToList();
    }

    private static List<IReadOnlyList<string>> MapRows(
        LibConfigTableDefinition table,
        IReadOnlyList<IReadOnlyList<string>> rows,
        Func<string, bool> mapFileExists,
        Func<string, bool> tableLoaded,
        List<string> notes,
        out int skipped)
    {
        var fileIndex = IndexOf(table, MapFileField);
        var idIndex = IndexOf(table, "ID");
        var nameColumns = TableNameColumns.Select(column => (Column: column, Index: table.Fields.ToList().FindIndex(field => field.Name == column))).Where(pair => pair.Index >= 0).ToList();
        var kept = new List<IReadOnlyList<string>>();
        skipped = 0;
        foreach (var row in rows)
        {
            var file = row[fileIndex].Replace('\\', '/');
            file = file[(file.LastIndexOf('/') + 1)..];
            if (!mapFileExists(file))
            {
                skipped++;
                notes.Add($"map {row[idIndex]}: {file} is not in the client map folder");
                continue;
            }

            var copy = row.ToList();
            foreach (var (column, index) in nameColumns)
            {
                var name = copy[index].Trim();
                if (name.Length > 0 && !tableLoaded(name))
                {
                    notes.Add($"map {row[idIndex]}: {column} {name} is not loaded, cleared");
                    copy[index] = string.Empty;
                }
            }

            kept.Add(copy);
        }

        return kept;
    }

    private static int IndexOf(LibConfigTableDefinition table, string field)
    {
        var index = table.Fields.ToList().FindIndex(candidate => candidate.Name == field);
        if (index < 0) throw new InvalidDataException($"The libconfig table {table.Name} has no {field} column.");
        return index;
    }

    private static List<string> Keys(IEnumerable<int> values) => values.Select(value => value.ToString(CultureInfo.InvariantCulture)).ToList();

    private static string ComputeFingerprint()
    {
        var builder = new StringBuilder();
        foreach (var rule in Rules)
        {
            builder.Append(rule.Table).Append(':').Append(rule.KeyField).Append(':').Append(rule.Keys is null ? "*" : string.Join(',', rule.Keys)).Append(':')
                .Append(rule.ExcludeKeys is null ? string.Empty : string.Join(',', rule.ExcludeKeys)).Append(':')
                .Append(rule.Drops is null ? string.Empty : string.Join(',', rule.Drops.Select(drop => $"{drop.Column}={drop.Value}/{drop.CountColumn}"))).Append(';');
        }

        foreach (var file in MapFiles) builder.Append(file).Append(';');
        foreach (var map in LeftOutDestinations) builder.Append(map).Append(';');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())))[..FingerprintLength].ToLowerInvariant();
    }
}
