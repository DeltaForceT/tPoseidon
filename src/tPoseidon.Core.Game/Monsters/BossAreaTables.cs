using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public sealed record BossAreaInfoNotice(uint Id, ushort MoveToZoneId, ushort MoveToDestId, IReadOnlyList<ushort> Zones);

public sealed record BossAreaZoneNotice(uint Id, bool Flag, IReadOnlyList<ushort> Zones);

public sealed class BossAreaTables
{
    public static BossAreaTables Empty { get; } = new(Array.Empty<BossAreaInfoEntry>(), Array.Empty<BossAreaNotifyEntry>());

    private readonly Dictionary<int, BossAreaInfoEntry> _info = new();
    private readonly Dictionary<int, BossAreaNotifyEntry> _notify = new();

    public BossAreaTables(IEnumerable<BossAreaInfoEntry> info, IEnumerable<BossAreaNotifyEntry> notify)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(notify);
        foreach (var row in info) _info.TryAdd(row.Id, row);
        foreach (var row in notify) _notify.TryAdd(row.Id, row);
    }

    public const int InstancedKillZoneType = 3;
    public const int OpenKillZoneType = 0xD;

    public static bool AnnouncesKill(int zoneType, bool perInstance) =>
        zoneType == InstancedKillZoneType || (!perInstance && zoneType == OpenKillZoneType);

    public int InfoCount => _info.Count;

    public int NotifyCount => _notify.Count;

    public BossAreaInfoEntry? InfoOf(int zoneId) => _info.GetValueOrDefault(zoneId);

    public BossAreaNotifyEntry? NotifyOf(int zoneId) => _notify.GetValueOrDefault(zoneId);

    public BossAreaInfoNotice? InfoNotice(int zoneId) =>
        InfoOf(zoneId) is { } info
            ? new BossAreaInfoNotice((uint)info.Id, (ushort)info.MoveToZoneId, (ushort)info.MoveToDestId, info.SourceZones.Select(zone => (ushort)zone).ToArray())
            : null;

    public BossAreaZoneNotice? ZoneNotice(int zoneId, bool spawned)
    {
        var info = InfoOf(zoneId);
        var notify = NotifyOf(zoneId);
        uint id = 0;
        var zones = new List<ushort>();
        if (info is not null && !spawned)
        {
            id = (uint)info.Id;
            zones.AddRange(info.SourceZones.Select(zone => (ushort)zone));
        }
        if (notify is not null)
        {
            id = (uint)notify.Id;
            zones.AddRange(notify.SourceZones.Select(zone => (ushort)zone));
        }
        return zones.Count == 0 ? null : new BossAreaZoneNotice(id, spawned, zones);
    }
}
