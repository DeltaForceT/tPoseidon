using System.Collections.Concurrent;
using tPoseidon.Core.Net.World;

internal sealed class ZoneAckController
{
    private enum Outcome
    {
        Accepted,
        Cancelled,
    }

    private sealed class Arrival
    {
        public InGameSessionState? Player;
        public Outcome? Held;
    }

    private readonly ConcurrentDictionary<ulong, Arrival> _arrivals = new();
    private readonly Func<ulong, InGameSessionState?> _find;
    private readonly Action<string> _log;

    public ZoneAckController(Func<ulong, InGameSessionState?> find, Action<string> log)
    {
        _find = find ?? throw new ArgumentNullException(nameof(find));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task LeaveZoneCancelledAsync(ulong charUid)
    {
        if (_find(charUid) is not { } player)
        {
            _log($"leave-zone cancel for char 0x{charUid:X16}: no live session");
            return;
        }
        await RefuseLeaveAsync(player).ConfigureAwait(false);
    }

    public async Task RefuseLeaveAsync(InGameSessionState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.WarpGuard.Release();
        _log($"leave-zone cancelled for 0x{player.PlayerEntityId:X4}; answering 0x009B");
        await ZoneRefusals.SendAsync(player.SendFrameAsync, ZoneRefusalFrames.LeaveZoneCancelled, default).ConfigureAwait(false);
    }

    public void ExpectArrival(ulong charUid) => _arrivals[charUid] = new Arrival();

    public Task ArrivedAsync(ulong charUid, InGameSessionState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!_arrivals.TryGetValue(charUid, out var arrival)) return Task.CompletedTask;
        Outcome? held;
        lock (arrival)
        {
            arrival.Player = player;
            held = arrival.Held;
            arrival.Held = null;
        }
        if (held is not { } outcome) return Task.CompletedTask;
        _arrivals.TryRemove(new KeyValuePair<ulong, Arrival>(charUid, arrival));
        return Apply(outcome, player);
    }

    public Task EnterZoneCancelledAsync(ulong charUid) => Answer(charUid, Outcome.Cancelled);

    public Task EnterZoneAcceptedAsync(ulong charUid) => Answer(charUid, Outcome.Accepted);

    private Task Answer(ulong charUid, Outcome outcome)
    {
        if (_arrivals.TryGetValue(charUid, out var arrival))
        {
            InGameSessionState? player;
            lock (arrival)
            {
                player = arrival.Player;
                if (player is null) arrival.Held = outcome;
            }
            if (player is null)
            {
                _log($"enter-zone {Name(outcome)} for char 0x{charUid:X16}: the arriving connection is not registered yet; held until it is");
                return Task.CompletedTask;
            }
            _arrivals.TryRemove(new KeyValuePair<ulong, Arrival>(charUid, arrival));
            return Apply(outcome, player);
        }
        if (_find(charUid) is not { } live)
        {
            _log($"enter-zone {Name(outcome)} for char 0x{charUid:X16}: no live session");
            return Task.CompletedTask;
        }
        return Apply(outcome, live);
    }

    private static string Name(Outcome outcome) => outcome == Outcome.Accepted ? "ack" : "cancel";

    private Task Apply(Outcome outcome, InGameSessionState player) =>
        outcome == Outcome.Accepted ? AcceptedAsync(player) : CancelledAsync(player);

    private async Task CancelledAsync(InGameSessionState player)
    {
        _log($"enter-zone cancelled for 0x{player.PlayerEntityId:X4}; answering 0x009E");
        await ZoneRefusals.SendAsync(player.SendFrameAsync, ZoneRefusalFrames.EnterZoneRefused, default).ConfigureAwait(false);
    }

    private async Task AcceptedAsync(InGameSessionState player)
    {
        if (!ZoneRefusalFrames.ValidZone(player.MapId))
        {
            _log($"enter-zone ack for 0x{player.PlayerEntityId:X4}: zone {player.MapId} is invalid; answering 0x009E");
            await ZoneRefusals.SendAsync(player.SendFrameAsync, ZoneRefusalFrames.EnterZoneRefused, default).ConfigureAwait(false);
            return;
        }
        _log($"enter-zone acknowledged for 0x{player.PlayerEntityId:X4}");
    }
}
