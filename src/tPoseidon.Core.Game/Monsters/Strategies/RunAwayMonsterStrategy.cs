using tPoseidon.Core.Data;

namespace tPoseidon.Core.Game.Monsters.Strategies;

public sealed class RunAwayMonsterStrategy : BaseMonsterStrategy
{
    public override MonsterAType Atype => MonsterAType.RunAwayMonster;
    public override string ClassName => nameof(RunAwayMonsterStrategy);
}
