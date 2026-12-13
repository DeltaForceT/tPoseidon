using tPoseidon.Core.Data;

namespace tPoseidon.Core.Game.Combat;

public static class MonsterOwnership
{
    public static bool TakesOwner(ushort currentOwner, ushort attacker, bool damaged, bool takesWithoutDamage) =>
        currentOwner == MonsterEntity.NoOwner
            ? damaged || takesWithoutDamage
            : currentOwner != attacker && damaged;
}
