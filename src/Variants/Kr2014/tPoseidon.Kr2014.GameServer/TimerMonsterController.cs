using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.World;

internal sealed class TimerMonsterController
{
    private readonly TimerMonsterSchedule _schedule;
    private readonly Func<int, bool> _hostsZone;
    private readonly Func<IReadOnlyCollection<ushort>> _spawnZones;
    private readonly Func<ushort, IReadOnlyCollection<MonsterEntity>> _monstersOn;
    private readonly Func<MonsterEntity, Task> _remove;
    private readonly Func<ushort, ushort, byte[], Task> _sendRemoved;
    private readonly Func<byte[], Task> _notifySystem;
    private readonly Action<ushort> _reopen;
    private readonly Action<string> _log;

    public TimerMonsterController(
        TimerMonsterSchedule schedule,
        Func<int, bool> hostsZone,
        Func<IReadOnlyCollection<ushort>> spawnZones,
        Func<ushort, IReadOnlyCollection<MonsterEntity>> monstersOn,
        Func<MonsterEntity, Task> remove,
        Func<ushort, ushort, byte[], Task> sendRemoved,
        Func<byte[], Task> notifySystem,
        Action<ushort> reopen,
        Action<string> log)
    {
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        _hostsZone = hostsZone ?? throw new ArgumentNullException(nameof(hostsZone));
        _spawnZones = spawnZones ?? throw new ArgumentNullException(nameof(spawnZones));
        _monstersOn = monstersOn ?? throw new ArgumentNullException(nameof(monstersOn));
        _remove = remove ?? throw new ArgumentNullException(nameof(remove));
        _sendRemoved = sendRemoved ?? throw new ArgumentNullException(nameof(sendRemoved));
        _notifySystem = notifySystem ?? throw new ArgumentNullException(nameof(notifySystem));
        _reopen = reopen ?? throw new ArgumentNullException(nameof(reopen));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task TickAsync(DateTimeOffset now)
    {
        foreach (var notice in _schedule.Tick(now, _hostsZone))
        {
            await ApplyAsync(notice).ConfigureAwait(false);
        }
    }

    public void Modify(ReadOnlySpan<byte> body, System.Text.Encoding text)
    {
        var request = TimerMonsterFrames.ReadModify(body, text);
        if (_schedule.TryModify(request.Incoming, request.TimerId, request.Field, request.Value, out var line)) _log(line);
    }

    private async Task ApplyAsync(TimerMonsterNotice notice)
    {
        var state = notice.State;
        switch (notice.Event)
        {
            case TimerMonsterEvent.WarnCreate:
                _log($"*** Timer Monster Create Before 2 mins, timerID:{state.TimerId}");
                await NotifyAsync(state, notice.Event).ConfigureAwait(false);
                break;
            case TimerMonsterEvent.Create:
                _log($"*** Timer Monster Create !!!!, timerID:{state.TimerId}");
                await NotifyAsync(state, notice.Event).ConfigureAwait(false);
                foreach (var zone in ZonesOf(state).Where(zone => state.Map != TimerMonsterTables.AllZones || _schedule.AllTypeZones.Contains(zone))) _reopen(zone);
                break;
            case TimerMonsterEvent.WarnRemove:
                _log($"*** Timer Monster Remove At Soon, timerID:{state.TimerId}");
                await NotifyAsync(state, notice.Event).ConfigureAwait(false);
                break;
            case TimerMonsterEvent.Remove:
                if (state.Map != TimerMonsterTables.AllZones && !_hostsZone(state.Map)) return;
                foreach (var zone in ZonesOf(state)) await RemoveFromAsync(zone, state.MonsterId).ConfigureAwait(false);
                _log($"*** Timer Monster Remove !!!!, timerID:{state.TimerId}");
                break;
        }
    }

    private IEnumerable<ushort> ZonesOf(TimerMonsterState state)
    {
        if (state.Map != TimerMonsterTables.AllZones) return _hostsZone(state.Map) ? [(ushort)state.Map] : [];
        return _spawnZones();
    }

    private async Task NotifyAsync(TimerMonsterState state, TimerMonsterEvent kind)
    {
        if (state.Map == TimerMonsterTables.AllZones)
        {
            if (_spawnZones().Count == 0) return;
        }
        else if (!_hostsZone(state.Map))
        {
            return;
        }
        await _notifySystem(TimerMonsterFrames.NoticeFor(state.Map == TimerMonsterTables.AllZones ? TimerMonsterFrames.ClientAllRegion : (uint)state.Map, (byte)kind)).ConfigureAwait(false);
    }

    private async Task RemoveFromAsync(ushort zone, int monsterId)
    {
        var found = _monstersOn(zone).Where(monster => monster.MonsterParamId == monsterId).ToArray();
        foreach (var scene in found.GroupBy(monster => monster.InstanceKey))
        {
            var ids = new List<ushort>();
            foreach (var monster in scene)
            {
                ids.Add(monster.EntityId);
                await _remove(monster).ConfigureAwait(false);
            }
            await _sendRemoved(zone, scene.Key, TimerMonsterFrames.RemovedFor(ids)).ConfigureAwait(false);
        }
    }
}
