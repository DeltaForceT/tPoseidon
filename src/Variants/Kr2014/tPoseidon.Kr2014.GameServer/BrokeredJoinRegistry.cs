using System.Collections.Concurrent;

namespace tPoseidon.Kr2014.GameServer;

public sealed record BrokeredJoin(
    ulong CharUid,
    ushort FromZone,
    ushort ToZone,
    uint Token,
    DateTimeOffset PreparedAtUtc,
    byte ChangeZoneType = 0,
    ushort StartX = 0,
    ushort StartY = 0);

public enum BrokeredJoinTake
{
    NothingRegistered,
    TokenMismatch,
    Taken,
}

public sealed class BrokeredJoinRegistry
{
    private readonly ConcurrentDictionary<ulong, BrokeredJoin> _pending = new();
    private readonly TimeSpan _ttl;

    public BrokeredJoinRegistry(TimeSpan ttl)
    {
        _ttl = ttl;
    }

    public void Register(BrokeredJoin join) => _pending[join.CharUid] = join;

    public BrokeredJoinTake TryConsume(ulong charUid, uint echoedByClient, out BrokeredJoin join)
    {
        join = default!;
        if (!_pending.TryGetValue(charUid, out var registered)) return BrokeredJoinTake.NothingRegistered;
        if (DateTimeOffset.UtcNow - registered.PreparedAtUtc > _ttl)
        {
            _pending.TryRemove(new KeyValuePair<ulong, BrokeredJoin>(charUid, registered));
            return BrokeredJoinTake.NothingRegistered;
        }
        if (!tPoseidon.Core.Game.Warp.LandingToken.Matches(registered.Token, echoedByClient)) return BrokeredJoinTake.TokenMismatch;
        if (!_pending.TryRemove(new KeyValuePair<ulong, BrokeredJoin>(charUid, registered))) return BrokeredJoinTake.NothingRegistered;
        join = registered;
        return BrokeredJoinTake.Taken;
    }
}
