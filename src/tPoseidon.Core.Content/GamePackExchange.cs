using System.Globalization;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public static class PackSections
{
    public const string Skills = "skills";

    public const string Items = "items";

    public const string Monsters = "monsters";

    public const string Recipes = "recipes";

    public const string Music = "music";

    public const string Other = "other";

    public static IReadOnlyList<string> All { get; } = [Skills, Items, Monsters, Recipes, Music, Other];

    public static string Of(string table)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        if (ItemNames.EditableTables.Contains(table, StringComparer.Ordinal) || ItemNames.GearTables.Contains(table, StringComparer.Ordinal)) return Items;
        if (MonsterNames.EditableTables.Contains(table, StringComparer.Ordinal)) return Monsters;
        if (RecipeNames.EditableTables.Contains(table, StringComparer.Ordinal)) return Recipes;
        if (MapMusicNames.Owns(table)) return Music;
        return table.StartsWith("ESA", StringComparison.Ordinal) || string.Equals(table, "SkillParam2", StringComparison.Ordinal) ? Skills : Other;
    }

    public static IReadOnlyList<string> SectionsIn(OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var present = pack.Cells.Select(cell => cell.Table).Concat(pack.AddedRows.Select(row => row.Table)).Concat(pack.AddedTables.Select(table => table.Name)).Select(Of).ToHashSet(StringComparer.Ordinal);
        return [.. All.Where(present.Contains)];
    }

    public static OverridePack Filter(OverridePack pack, IReadOnlyCollection<string> sections)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(sections);
        var chosen = new HashSet<string>(sections, StringComparer.Ordinal);
        var copy = new OverridePack { Name = pack.Name, Enabled = pack.Enabled };
        foreach (var cell in pack.Cells.Where(cell => chosen.Contains(Of(cell.Table))))
        {
            copy.Set(cell.Table, cell.Row, cell.Field, cell.Value);
        }

        foreach (var cell in pack.Originals.Where(cell => chosen.Contains(Of(cell.Table))))
        {
            copy.SetOriginal(cell.Table, cell.Row, cell.Field, cell.Value);
        }

        foreach (var table in pack.AddedTables.Where(table => chosen.Contains(Of(table.Name))))
        {
            copy.AddTable(table.Name, table.Like);
        }

        foreach (var row in pack.AddedRows.Where(row => chosen.Contains(Of(row.Table))))
        {
            copy.AddRow(row.Table, row.Key, row.Like);
        }

        return copy;
    }
}

public enum ImportKind
{
    New,
    Changed,
    Same,
}

public sealed record ImportChange(string Table, string Row, string Field, string? Current, string Incoming, ImportKind Kind, bool IsRow = false);

public sealed record ImportRemap(string Table, string From, string To);

public sealed record ImportSkip(string Table, string Row, string Field);

public sealed record ImportPlan(OverridePack Merged, IReadOnlyList<ImportChange> Changes, IReadOnlyList<ImportRemap> Remaps, IReadOnlyList<ImportSkip> Skipped, IReadOnlyList<string> Sections)
{
    public int NewCount => Changes.Count(change => change.Kind == ImportKind.New);

    public int ChangedCount => Changes.Count(change => change.Kind == ImportKind.Changed);

    public int SameCount => Changes.Count(change => change.Kind == ImportKind.Same);

    public bool HasWork => NewCount + ChangedCount > 0;
}

public sealed record ImportSource(string Name, DateTime? CreatedUtc, IReadOnlyList<string> Sections, OverridePack Pack);

public static class GamePackExchange
{
    public const string Format = "tposeidon-game-pack-export";

    public const int Version = 1;

    public static void Export(string path, OverridePack pack, IReadOnlyCollection<string> sections, DateTime now)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(pack);
        var filtered = PackSections.Filter(pack, sections);
        filtered.SaveExport(path, Format, Version, now, [.. PackSections.All.Where(sections.Contains)]);
    }

    public static ImportSource? Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!OverridePack.TryReadExport(path, out var header, out var pack) || header is null || !string.Equals(header.Format, Format, StringComparison.Ordinal) || header.Version != Version)
        {
            return null;
        }

        return new ImportSource(pack.Name, header.Created, [.. PackSections.All.Where(section => PackSections.SectionsIn(pack).Contains(section))], pack);
    }

    public static ImportPlan Plan(OverridePack current, OverridePack incoming, IReadOnlyCollection<string> sections, ContentBase baseData, Func<string, IReadOnlyList<PackIdRange>> claims)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(incoming);
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(baseData);
        ArgumentNullException.ThrowIfNull(claims);
        var wanted = PackSections.Filter(incoming, sections);
        var remaps = new List<ImportRemap>();
        var assigned = new Dictionary<(string Space, string Id), string>();
        var takenNow = new Dictionary<string, List<PackIdRange>>(StringComparer.Ordinal);
        foreach (var row in wanted.AddedRows)
        {
            var space = SpaceOf(row.Table);
            if (space is null || assigned.ContainsKey((space, row.Key)))
            {
                continue;
            }

            if (!Conflicts(current, wanted, baseData, claims, space, row.Key))
            {
                continue;
            }

            if (Next(current, wanted, baseData, claims, space, row.Key, takenNow) is not { } fresh)
            {
                continue;
            }

            assigned[(space, row.Key)] = fresh;
            foreach (var table in TablesOf(space))
            {
                if (wanted.IsAdded(table, row.Key))
                {
                    remaps.Add(new ImportRemap(table, row.Key, fresh));
                }
            }
        }

        var mapped = Remap(wanted, assigned);
        var merged = current.Clone();
        var changes = new List<ImportChange>();
        var skipped = new List<ImportSkip>();
        foreach (var table in mapped.AddedTables)
        {
            if (!merged.IsAddedTable(table.Name))
            {
                merged.AddTable(table.Name, table.Like);
            }
        }

        foreach (var added in mapped.AddedRows)
        {
            if (merged.IsAdded(added.Table, added.Key))
            {
                changes.Add(new ImportChange(added.Table, added.Key, string.Empty, added.Like, added.Like, ImportKind.Same, true));
                continue;
            }

            merged.AddRow(added.Table, added.Key, added.Like);
            changes.Add(new ImportChange(added.Table, added.Key, string.Empty, null, added.Like, ImportKind.New, true));
        }

        foreach (var cell in mapped.Cells)
        {
            if (!mapped.IsAdded(cell.Table, cell.Row) && MissingRow(baseData, cell.Table, cell.Row))
            {
                skipped.Add(new ImportSkip(cell.Table, cell.Row, cell.Field));
                continue;
            }

            var has = merged.TryGet(cell.Table, cell.Row, cell.Field, out var existing);
            var kind = !has ? ImportKind.New : string.Equals(existing, cell.Value, StringComparison.Ordinal) ? ImportKind.Same : ImportKind.Changed;
            changes.Add(new ImportChange(cell.Table, cell.Row, cell.Field, has ? existing : null, cell.Value, kind));
            if (kind == ImportKind.Same)
            {
                continue;
            }

            if (mapped.TryGetOriginal(cell.Table, cell.Row, cell.Field, out var original) && !merged.TryGetOriginal(cell.Table, cell.Row, cell.Field, out _))
            {
                merged.SetOriginal(cell.Table, cell.Row, cell.Field, original);
            }

            merged.Set(cell.Table, cell.Row, cell.Field, cell.Value);
        }

        return new ImportPlan(merged, changes, remaps, skipped, [.. PackSections.All.Where(sections.Contains)]);
    }

    private static string? SpaceOf(string table)
    {
        if (MapMusicNames.Owns(table)) return null;
        if (IsItemSpace(table)) return "items";
        if (ClaimFinder.Group(table) is { Count: > 1 } group) return group[0];
        if (RecipeNames.SpaceOf(table) is { Count: > 1 } recipes) return recipes[0].Table;
        return table;
    }

    private static bool IsItemSpace(string table) =>
        ContentIds.ItemTables.Contains(table, StringComparer.Ordinal) || ItemNames.GearTables.Contains(table, StringComparer.Ordinal) || string.Equals(table, ItemNames.AttributeTable, StringComparison.Ordinal);

    private static IReadOnlyList<string> TablesOf(string space)
    {
        if (space == "items") return [.. ContentIds.ItemTables, .. ItemNames.GearTables, ItemNames.AttributeTable];
        var group = ClaimFinder.Group(space);
        if (group.Count > 1) return group;
        return RecipeNames.SpaceOf(space) is { Count: > 1 } recipes ? [.. recipes.Select(kind => kind.Table)] : [space];
    }

    private static bool Conflicts(OverridePack current, OverridePack wanted, ContentBase baseData, Func<string, IReadOnlyList<PackIdRange>> claims, string space, string key)
    {
        if (!long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id))
        {
            return false;
        }

        foreach (var table in TablesOf(space))
        {
            if (current.IsAdded(table, key) && (!wanted.TryGetAdded(table, key, out var like) || !current.TryGetAdded(table, key, out var mine) || mine != like))
            {
                return true;
            }

            if (baseData.Table(table)?.KeyFields is { Count: 1 } keys && baseData.KeyValues(table, keys[0].Name).Contains(key))
            {
                return true;
            }

            if (claims(table).Any(range => range.Contains(id)))
            {
                return true;
            }
        }

        return false;
    }

    private static string? Next(OverridePack current, OverridePack wanted, ContentBase baseData, Func<string, IReadOnlyList<PackIdRange>> claims, string space, string oldKey, Dictionary<string, List<PackIdRange>> takenNow)
    {
        var tables = TablesOf(space);
        var anchor = tables.FirstOrDefault(table => baseData.Table(table)?.KeyFields is { Count: 1 }) ?? tables[0];
        if (!takenNow.TryGetValue(space, out var taken))
        {
            taken = [];
            foreach (var table in tables)
            {
                taken.AddRange(claims(table));
                foreach (var added in current.AddedIn(table).Concat(wanted.AddedIn(table)))
                {
                    if (long.TryParse(added.Key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
                    {
                        taken.Add(new PackIdRange(value, value));
                    }
                }
            }

            takenNow[space] = taken;
        }

        var found = ClaimFinder.Find(baseData, anchor, 1, taken);
        if (found is not { } range)
        {
            return null;
        }

        taken.Add(new PackIdRange(range.From, range.From));
        return range.From.ToString(CultureInfo.InvariantCulture);
    }

    private static OverridePack Remap(OverridePack pack, Dictionary<(string Space, string Id), string> assigned)
    {
        if (assigned.Count == 0)
        {
            return pack;
        }

        string Row(string table, string row) => SpaceOf(table) is { } space && assigned.TryGetValue((space, row), out var fresh) && (IsAdded(pack, table, row)) ? fresh : row;
        var itemRef = assigned.Where(pair => pair.Key.Space == "items").ToDictionary(pair => pair.Key.Id, pair => pair.Value, StringComparer.Ordinal);
        string Value(string table, string field, string value) => itemRef.Count > 0 && ReferencesItems(table, field) && itemRef.TryGetValue(value.Trim(), out var fresh) ? fresh : value;
        var result = new OverridePack { Name = pack.Name, Enabled = pack.Enabled };
        foreach (var table in pack.AddedTables)
        {
            result.AddTable(table.Name, table.Like);
        }

        foreach (var cell in pack.Cells)
        {
            result.Set(cell.Table, Row(cell.Table, cell.Row), cell.Field, Value(cell.Table, cell.Field, cell.Value));
        }

        foreach (var cell in pack.Originals)
        {
            result.SetOriginal(cell.Table, Row(cell.Table, cell.Row), cell.Field, cell.Value);
        }

        foreach (var row in pack.AddedRows)
        {
            result.AddRow(row.Table, Row(row.Table, row.Key), row.Like);
        }

        return result;
    }

    private static bool IsAdded(OverridePack pack, string table, string row)
    {
        if (pack.IsAdded(table, row))
        {
            return true;
        }

        return TablesOf(SpaceOf(table) ?? table).Any(other => pack.IsAdded(other, row));
    }

    private static bool ReferencesItems(string table, string field)
    {
        if (RecipeNames.KindOf(table) is { } kind)
        {
            return kind.ItemFields.Contains(field, StringComparer.Ordinal);
        }

        return string.Equals(table, ItemNames.SetTable, StringComparison.Ordinal) && (field.StartsWith("ItemID", StringComparison.Ordinal) || field.StartsWith("Item", StringComparison.Ordinal) && field.Length > 4 && field[4..].All(char.IsDigit));
    }

    private static bool MissingRow(ContentBase baseData, string table, string row)
    {
        if (baseData.Table(table)?.KeyFields is not { Count: 1 } keys)
        {
            return false;
        }

        return !baseData.KeyValues(table, keys[0].Name).Contains(row);
    }
}
