using System.Collections.Concurrent;
using System.Text;

namespace tPoseidon.Core.Game.Wedding;

public sealed class WeddingHallManager
{
    public const ushort NoHallKey = 0xFFFF;
    private const int KeySpan = 0xFFF0;

    private readonly ConcurrentDictionary<ulong, WeddingHall> _byCouple = new();
    private readonly ConcurrentDictionary<ulong, ushort> _keys = new();
    private int _lastKey;

    public ushort KeyOf(ulong coupleCode) =>
        _keys.GetOrAdd(coupleCode, _ => (ushort)(Interlocked.Increment(ref _lastKey) % KeySpan + 1));

    public WeddingHall? FindInvited(ulong characterId) =>
        _byCouple.Values.FirstOrDefault(hall => hall.IsInvited(characterId));

    public WeddingHall? Find(ushort zone, ulong characterId) =>
        _byCouple.Values.FirstOrDefault(hall => hall.Zone == zone && hall.IsInvited(characterId));

    public bool TryOpen(WeddingHall hall)
    {
        ArgumentNullException.ThrowIfNull(hall);
        return _byCouple.TryAdd(hall.CoupleCode, hall);
    }

    public bool Close(WeddingHall hall)
    {
        ArgumentNullException.ThrowIfNull(hall);
        return _byCouple.TryRemove(new KeyValuePair<ulong, WeddingHall>(hall.CoupleCode, hall));
    }

    public IReadOnlyCollection<WeddingHall> Halls => _byCouple.Values.ToArray();
}

public sealed class WeddingHall
{
    private readonly object _gate = new();
    private readonly HashSet<ulong> _guests = new();
    private readonly HashSet<ulong> _invited;
    private string _groomMessage;
    private string _brideMessage;

    public WeddingHall(
        ushort zone, ulong coupleCode, ulong masterId, WeddingPartner groom, WeddingPartner bride, IEnumerable<ulong> invited, WeddingCeremony ceremony,
        string groomMessage = "", string brideMessage = "")
    {
        ArgumentNullException.ThrowIfNull(invited);
        Zone = zone;
        CoupleCode = coupleCode;
        MasterId = masterId;
        Groom = groom ?? throw new ArgumentNullException(nameof(groom));
        Bride = bride ?? throw new ArgumentNullException(nameof(bride));
        Ceremony = ceremony ?? throw new ArgumentNullException(nameof(ceremony));
        _invited = new HashSet<ulong>(invited);
        _groomMessage = groomMessage ?? throw new ArgumentNullException(nameof(groomMessage));
        _brideMessage = brideMessage ?? throw new ArgumentNullException(nameof(brideMessage));
    }

    public ushort Zone { get; }
    public ushort Key { get; init; }
    public ulong CoupleCode { get; }
    public ulong MasterId { get; }
    public WeddingPartner Groom { get; }
    public WeddingPartner Bride { get; }
    public WeddingCeremony Ceremony { get; }

    public string GroomMessage
    {
        get
        {
            lock (_gate) return _groomMessage;
        }
    }

    public string BrideMessage
    {
        get
        {
            lock (_gate) return _brideMessage;
        }
    }

    public void SetMessage(bool bride, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_gate)
        {
            if (bride) _brideMessage = text;
            else _groomMessage = text;
        }
    }

    public bool IsMember(ulong characterId) => characterId == Groom.CharacterId || characterId == Bride.CharacterId;

    public bool IsInvited(ulong characterId) => IsMember(characterId) || _invited.Contains(characterId);

    public bool Join(ulong characterId)
    {
        if (!IsInvited(characterId)) return false;
        if (IsMember(characterId)) return true;
        lock (_gate) _guests.Add(characterId);
        return true;
    }

    public IReadOnlyList<ulong> Guests
    {
        get
        {
            lock (_gate) return _guests.ToArray();
        }
    }
}

public sealed record WeddingPartner(ulong CharacterId, string Name);

public static class WeddingMessageRules
{
    public const int BufferBytes = 0x80;

    public static string Read(ReadOnlySpan<byte> payload, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var end = payload.IndexOf((byte)0);
        return end < 0 ? string.Empty : Fit(encoding.GetString(payload[..end]), encoding);
    }

    public static string Fit(string text, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(encoding);
        var room = BufferBytes - 1;
        if (encoding.GetByteCount(text) <= room) return text;
        var kept = 0;
        var bytes = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var size = encoding.GetByteCount(rune.ToString());
            if (bytes + size > room) break;
            bytes += size;
            kept += rune.Utf16SequenceLength;
        }
        return text[..kept];
    }
}
