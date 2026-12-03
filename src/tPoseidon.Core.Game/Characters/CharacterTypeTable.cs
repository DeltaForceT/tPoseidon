namespace tPoseidon.Core.Game.Characters;

public static class CharacterTypeTable
{
    public const int FirstType = 1;
    public const int LastType = 27;

    private static readonly bool[] MaleClass =
    [
        false, true, false, true, false, true, false, true, false,
        false, true, false, true, false, true, false, true, false,
        false, true, false, true, false, true, false, true, false,
    ];

    public static bool InTable(int characterType) => characterType is >= FirstType and <= LastType;

    public static bool IsMaleClass(int characterType) => InTable(characterType) && MaleClass[characterType - FirstType];

    public static bool IsFemale(int characterType) => !IsMaleClass(characterType);

    public static bool ClassesDiffer(int firstType, int secondType) =>
        InTable(firstType) && InTable(secondType) && IsMaleClass(firstType) != IsMaleClass(secondType);
}
