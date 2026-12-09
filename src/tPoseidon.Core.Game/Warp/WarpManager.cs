using System.Collections.Concurrent;

namespace tPoseidon.Core.Game.Warp;

public sealed class WarpManager
{
    public static readonly TimeSpan DefaultTimeToLive = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<uint, PendingWarpEntry> _byToken = new();
    private readonly ConcurrentDictionary<ulong, DateTime> _landingClaims = new();
    private readonly TimeSpan _ttl;
    private long _nextToken = 0x00001000;

    public WarpManager(TimeSpan? ttl = null)
    {
        _ttl = ttl ?? DefaultTimeToLive;
    }

    public bool TryBegin(PendingWarp warp, out uint token)
    {
        foreach (var kv in _byToken)
        {
            if (kv.Value.Warp.CharacterId == warp.CharacterId
                && kv.Value.Expires >= DateTime.UtcNow)
            {
                token = kv.Key;
                return false;
            }
        }

        token = (uint)Interlocked.Increment(ref _nextToken);
        _byToken[token] = new PendingWarpEntry(warp, DateTime.UtcNow + _ttl);
        return true;
    }

    public PendingWarp? ConsumeByCharId(ulong characterId)
    {
        foreach (var kv in _byToken)
        {
            if (kv.Value.Warp.CharacterId == characterId)
            {
                if (_byToken.TryRemove(kv.Key, out var entry))
                    return entry.Expires < DateTime.UtcNow ? null : entry.Warp;
                return null;
            }
        }
        return null;
    }

    public bool TryConsumeLanding(ulong characterId, uint echoedByClient, out PendingWarp warp)
    {
        foreach (var kv in _byToken)
        {
            if (kv.Value.Warp.CharacterId != characterId) continue;
            if (!LandingToken.Matches(kv.Key, echoedByClient)) break;
            if (_byToken.TryRemove(kv.Key, out var entry) && entry.Expires >= DateTime.UtcNow)
            {
                warp = entry.Warp;
                return true;
            }
            break;
        }
        warp = default!;
        return false;
    }

    public bool TryClaimLanding(ulong characterId)
    {
        var now = DateTime.UtcNow;
        if (_landingClaims.TryAdd(characterId, now + _ttl))
        {
            return true;
        }

        if (_landingClaims.TryGetValue(characterId, out var expires) && expires < now
            && _landingClaims.TryUpdate(characterId, now + _ttl, expires))
        {
            return true;
        }

        return false;
    }

    public void ReleaseLandingClaim(ulong characterId) =>
        _landingClaims.TryRemove(characterId, out _);

    private readonly record struct PendingWarpEntry(PendingWarp Warp, DateTime Expires);
}

public sealed record PendingWarp
{
    public required ulong CharacterId { get; init; }
    public required ushort SourceMapId { get; init; }
    public required ushort DestMapId { get; init; }
    public required ushort SpawnX { get; init; }
    public required ushort SpawnY { get; init; }
    public byte ChangeType { get; init; }
}
