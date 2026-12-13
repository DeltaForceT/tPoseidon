using tPoseidon.Core.LibConfig;

internal static class InstancedMaps
{
    private const ushort FirstSoloRoomKey = 0xFFFE;

    private static IReadOnlySet<ushort> _maps = new HashSet<ushort>();
    private static IReadOnlySet<ushort> _partyMaps = new HashSet<ushort>();
    private static IReadOnlySet<ushort> _hallMaps = new HashSet<ushort>();
    private static IReadOnlySet<ushort> _arenaMaps = new HashSet<ushort>();
    private static int _nextSoloRoomKey = FirstSoloRoomKey;

    public static void Register(IEnumerable<ushort> maps, IEnumerable<ushort>? partyMaps = null, IEnumerable<ushort>? hallMaps = null, IEnumerable<ushort>? arenaMaps = null)
    {
        ArgumentNullException.ThrowIfNull(maps);
        var party = (partyMaps ?? Array.Empty<ushort>()).ToHashSet();
        var halls = (hallMaps ?? Array.Empty<ushort>()).ToHashSet();
        var arenas = (arenaMaps ?? Array.Empty<ushort>()).ToHashSet();
        Volatile.Write(ref _partyMaps, party);
        Volatile.Write(ref _hallMaps, halls);
        Volatile.Write(ref _arenaMaps, arenas);
        Volatile.Write(ref _maps, maps.Concat(party).Concat(halls).Concat(arenas).ToHashSet());
    }

    public static IReadOnlyList<ushort> PlayerRoomsWithoutControllers(IEnumerable<MapKindEntry> kinds, IReadOnlySet<int> mapsWithContent)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(mapsWithContent);
        return kinds
            .Where(kind => kind.Id is > 0 and <= ushort.MaxValue && kind.KeyKind == InstanceKeyKind.PerPlayer && !mapsWithContent.Contains(kind.Id))
            .Select(kind => (ushort)kind.Id)
            .ToArray();
    }

    public static bool Contains(ushort mapId) => Volatile.Read(ref _maps).Contains(mapId);

    public static bool IsPartyRoom(ushort mapId) => Volatile.Read(ref _partyMaps).Contains(mapId);

    public static bool IsWeddingHall(ushort mapId) => Volatile.Read(ref _hallMaps).Contains(mapId);

    public static bool IsGuildArena(ushort mapId) => Volatile.Read(ref _arenaMaps).Contains(mapId);

    public static bool IsAssignedRoom(ushort mapId) => IsWeddingHall(mapId) || IsGuildArena(mapId);

    public static ushort PartyRoomKey(ushort partyId)
    {
        if (partyId != 0) return partyId;
        var key = Interlocked.Decrement(ref _nextSoloRoomKey) + 1;
        if (key <= ushort.MaxValue / 2) Interlocked.CompareExchange(ref _nextSoloRoomKey, FirstSoloRoomKey, key - 1);
        return (ushort)key;
    }
}
