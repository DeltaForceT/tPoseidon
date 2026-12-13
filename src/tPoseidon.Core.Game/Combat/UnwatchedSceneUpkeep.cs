using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Combat;

public static class UnwatchedSceneUpkeep
{
    private static readonly IReadOnlyDictionary<ushort, MonsterBattleTarget> NoTargets = new Dictionary<ushort, MonsterBattleTarget>();

    public static bool Run(
        ushort mapId,
        ushort instanceKey,
        ZoneGeometry? geometry,
        IReadOnlyCollection<MonsterEntity> monsters,
        MonsterBattleCycle battle,
        MonsterWanderCycle wander,
        Func<MonsterEntity, bool> recoveryBlocked,
        Func<MonsterEntity, bool> staysPut,
        DateTimeOffset now,
        PathScene? paths = null)
    {
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(wander);
        ArgumentNullException.ThrowIfNull(recoveryBlocked);
        ArgumentNullException.ThrowIfNull(staysPut);

        var busy = false;
        foreach (var monster in monsters)
        {
            MonsterNaturalRecovery.Tick(monster, battle.IsFighting(monster.EntityId), now, recoveryBlocked(monster));
            if (monster.Atype == MonsterAType.RunAwayMonster) monster.RunAwayHits.Advance(now.ToUnixTimeMilliseconds());
            busy = busy || battle.IsFighting(monster.EntityId) || monster.NeedsCare(now);
        }

        foreach (var left in battle.Tick(mapId, geometry, monsters, NoTargets, now, null, instanceKey, null, paths).OfType<MonsterBattleLeft>())
        {
            if (monsters.FirstOrDefault(monster => monster.EntityId == left.EntityId) is { } leaving)
            {
                leaving.DropAttackersExcept(Array.Empty<ushort>());
            }
        }

        if (geometry is null) return busy;
        var wanderers = monsters
            .Where(monster => monster.Atype != MonsterAType.EscortedNpcMonster && !battle.IsFighting(monster.EntityId) && !monster.IsHeld(now) && !staysPut(monster))
            .ToArray();
        foreach (var resting in monsters.Except(wanderers))
        {
            wander.Forget(resting.EntityId);
        }
        wander.Tick(geometry, wanderers, Array.Empty<(int X, int Y)>(), now, null, paths);
        return busy;
    }
}
