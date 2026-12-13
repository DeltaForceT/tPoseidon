namespace tPoseidon.Core.Game.SoulSeed;

public sealed class SoulSeedHandoff
{
    private readonly object _gate = new();
    private readonly Dictionary<ulong, (DateTimeOffset At, SoulSeedCarry Carry)> _held = new();

    public void Store(ulong characterId, SoulSeedCarry carry, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(carry);
        lock (_gate) _held[characterId] = (now, carry);
    }

    public SoulSeedCarry? Take(ulong characterId, DateTimeOffset now, TimeSpan timeToLive)
    {
        (DateTimeOffset At, SoulSeedCarry Carry) held;
        lock (_gate)
        {
            if (!_held.Remove(characterId, out held)) return null;
        }
        return now - held.At > timeToLive ? null : held.Carry;
    }
}
