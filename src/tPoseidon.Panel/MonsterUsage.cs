using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed record MonsterDropLine(int ItemId, string ItemName, float Rate, int Count, int Table);

public sealed record MonsterSpawnLine(string Map, float Ratio, int Max);

public sealed record MonsterUsageSources(
    IReadOnlyList<MonItemDropInfoEntry> DropRows,
    IReadOnlyList<MonItemTableDropEntry> DropTables,
    IReadOnlyList<MonZoneEntry> Zones,
    Func<int, string> ItemName);

public sealed class MonsterUsageIndex
{
    public const int SpawnLimit = 60;

    private readonly Dictionary<int, IReadOnlyList<MonsterDropLine>> _drops = [];

    private readonly Dictionary<int, List<MonsterSpawnLine>> _spawns = [];

    private MonsterUsageIndex()
    {
    }

    public static MonsterUsageIndex Empty { get; } = new();

    public int DropRowCount => _drops.Count;

    public static MonsterUsageIndex Build(MonsterUsageSources sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var index = new MonsterUsageIndex();
        var tables = sources.DropTables.GroupBy(table => table.Id).ToDictionary(group => group.Key, group => group.First());
        foreach (var row in sources.DropRows.GroupBy(row => row.Id).Select(group => group.First()))
        {
            var lines = new List<MonsterDropLine>();
            foreach (var item in row.Items.Where(item => item.ItemId > 0))
            {
                lines.Add(new MonsterDropLine(item.ItemId, sources.ItemName(item.ItemId), item.Rate, item.Count, 0));
            }

            foreach (var sub in row.SubTables)
            {
                if (!tables.TryGetValue(sub.TableId, out var table))
                {
                    continue;
                }

                foreach (var slot in table.Slots.Where(slot => slot.ItemId > 0))
                {
                    lines.Add(new MonsterDropLine(slot.ItemId, sources.ItemName(slot.ItemId), sub.Rate, slot.Count, sub.TableId));
                }
            }

            index._drops[row.Id] = lines;
        }

        foreach (var zone in sources.Zones)
        {
            if (!index._spawns.TryGetValue(zone.MonsterId, out var list))
            {
                list = [];
                index._spawns[zone.MonsterId] = list;
            }

            if (list.Count < SpawnLimit && !list.Any(line => line.Map == zone.MapName))
            {
                list.Add(new MonsterSpawnLine(zone.MapName, zone.Ratio, zone.Max));
            }
        }

        return index;
    }

    public IReadOnlyList<MonsterDropLine> DropsOf(int dropIndex) => _drops.TryGetValue(dropIndex, out var list) ? list : [];

    public IReadOnlyList<MonsterSpawnLine> SpawnsOf(int monsterId) => _spawns.TryGetValue(monsterId, out var list) ? list : [];
}
