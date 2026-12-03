using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Progression;

public sealed class MapEventRates
{
    public const double SlotMargin = 5e-5;

    private readonly IReadOnlyDictionary<int, ExpMapEventEntry> _rows;

    public MapEventRates(IReadOnlyDictionary<int, ExpMapEventEntry> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _rows = rows;
    }

    public static MapEventRates Empty { get; } = new(new Dictionary<int, ExpMapEventEntry>());

    public float ExpSlot(int mapId) => Slot(_rows.TryGetValue(mapId, out var row) ? row.ExpEvent : 0f);

    public float TmSlot(int mapId) => Slot(_rows.TryGetValue(mapId, out var row) ? row.TmEvent : 0f);

    public long ExpExtra(long baseGain, int mapId) => Extra(baseGain, ExpSlot(mapId));

    public long TmExtra(long baseGain, int mapId) => Extra(baseGain, TmSlot(mapId));

    public static float Slot(float eventRate) => (float)((double)eventRate + SlotMargin);

    public static long Extra(long baseGain, float slot)
    {
        if (baseGain <= 0 || !(slot > 0f)) return 0;
        return (long)Math.Truncate((double)baseGain * slot);
    }
}
