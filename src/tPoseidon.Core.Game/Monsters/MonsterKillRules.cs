namespace tPoseidon.Core.Game.Monsters;

public static class MonsterKillRules
{
    public const int BossType = 3;
    public const int DoppelGangerType = 4;
    public const int NonresidentBossType = 7;
    public const int RunAwayType = 13;

    public static bool DropsWithoutOwner(int monsterType) =>
        monsterType is BossType or DoppelGangerType or NonresidentBossType;

    public static bool GrantsExtraDrops(int monsterType) =>
        !DropsWithoutOwner(monsterType) && monsterType != RunAwayType;

    public static bool CountsSoulSeedKill(int monsterType) =>
        !DropsWithoutOwner(monsterType) && monsterType != RunAwayType;

    public static bool MoneyUsesModuloDraw(int monsterType) => DropsWithoutOwner(monsterType);
}
