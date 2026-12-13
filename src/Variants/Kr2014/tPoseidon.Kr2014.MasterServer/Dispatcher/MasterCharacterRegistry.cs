using System.Collections.Concurrent;
using tPoseidon.Core.Data;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher;

public sealed record PendingZoneTransfer(
    ushort SourceServerIndex,
    ushort ClientIndex,
    ushort DestServerIndex,
    ushort ToZone,
    short StartX,
    short StartY,
    byte ChangeType,
    uint Ticket);

public sealed class MasterCharacterObject
{
    private readonly object _gate = new();
    private PendingZoneTransfer? _pending;

    public MasterCharacterObject(ulong charUid, ushort zone, short x, short y)
    {
        CharUid = charUid;
        Zone = zone;
        X = x;
        Y = y;
    }

    public ulong CharUid { get; }

    public ushort Zone { get; private set; }

    public short X { get; private set; }

    public short Y { get; private set; }

    public PendingZoneTransfer? Pending
    {
        get { lock (_gate) return _pending; }
    }

    public void BeginTransfer(PendingZoneTransfer transfer)
    {
        lock (_gate) _pending = transfer;
    }

    public PendingZoneTransfer? TakeTransfer(uint ticket)
    {
        lock (_gate)
        {
            if (_pending is null || _pending.Ticket != ticket) return null;
            var taken = _pending;
            _pending = null;
            return taken;
        }
    }

    public PendingZoneTransfer? CancelTransfer()
    {
        lock (_gate)
        {
            var taken = _pending;
            _pending = null;
            return taken;
        }
    }

    public void Entered(ushort zone, short x, short y)
    {
        lock (_gate)
        {
            Zone = zone;
            X = x;
            Y = y;
            _pending = null;
        }
    }
}

public sealed class MasterCharacterRegistry
{
    private readonly ConcurrentDictionary<ulong, MasterCharacterObject> _objects = new();

    public MasterCharacterObject? Find(ulong charUid) =>
        _objects.TryGetValue(charUid, out var found) ? found : null;

    public MasterCharacterObject? Load(ulong charUid, ICharStore chars)
    {
        ArgumentNullException.ThrowIfNull(chars);
        if (charUid == 0) return null;
        var character = chars.GetCharacterById(charUid);
        if (character is null) return null;
        var created = new MasterCharacterObject(charUid, character.MapId, unchecked((short)character.PositionX), unchecked((short)character.PositionY));
        _objects[charUid] = created;
        return created;
    }

    public MasterCharacterObject? FindOrLoad(ulong charUid, ICharStore chars) =>
        Find(charUid) ?? Load(charUid, chars);
}
