namespace tPoseidon.Core.Game.Combat;

public static class CriticalShield
{
    public const int Condition = 0x800;
    public const int LevelGap = 100;
    public const int DodgeMasterAction = 1095;
    public const int SuperWaistSkill = 4202;
    public const int WaistAction = 1166;

    public static bool StartsWaist(int appliedAction, bool learnedSuperWaist) => appliedAction == DodgeMasterAction && learnedSuperWaist;

    public static bool Holds(int condition) => (condition & Condition) != 0;

    public static bool Cancels(bool holds, int attackerLevel, int defenderLevel) => holds && attackerLevel - defenderLevel < LevelGap;
}
