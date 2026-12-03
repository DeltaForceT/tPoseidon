using tPoseidon.Core.Net.World;

internal sealed class ZoneAckController
{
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

    public async Task EnterZoneCancelledAsync(ulong charUid)
    {
        if (_find(charUid) is not { } player)
        {
            _log($"enter-zone cancel for char 0x{charUid:X16}: no live session");
            return;
        }
        _log($"enter-zone cancelled for 0x{player.PlayerEntityId:X4}; answering 0x009E");
        await ZoneRefusals.SendAsync(player.SendFrameAsync, ZoneRefusalFrames.EnterZoneRefused, default).ConfigureAwait(false);
    }

    public async Task EnterZoneAcceptedAsync(ulong charUid)
    {
        if (_find(charUid) is not { } player)
        {
            _log($"enter-zone ack for char 0x{charUid:X16}: no live session");
            return;
        }
        if (!ZoneRefusalFrames.ValidZone(player.MapId))
        {
            _log($"enter-zone ack for 0x{player.PlayerEntityId:X4}: zone {player.MapId} is invalid; answering 0x009E");
            await ZoneRefusals.SendAsync(player.SendFrameAsync, ZoneRefusalFrames.EnterZoneRefused, default).ConfigureAwait(false);
            return;
        }
        _log($"enter-zone acknowledged for 0x{player.PlayerEntityId:X4}");
    }
}
