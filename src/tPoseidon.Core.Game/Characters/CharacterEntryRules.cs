using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Items;

namespace tPoseidon.Core.Game.Characters;

public static class CharacterEntryRules
{
    public const byte PointSumRefused = 0x11;
    public const byte LookRefused = 0x12;
    public const int LastHair = 36;

    public static byte? Refusal(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (!PointSumValid(character)) return PointSumRefused;
        return LookValid(character) ? null : LookRefused;
    }

    public static bool PointSumValid(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (character.Level == 0) return false;
        var sum = character.ApPoints + character.AcPoints + character.DxPoints + character.MaPoints + character.MdPoints
            + character.DaPoints + character.LkPoints + character.DpPoints + character.HvPoints
            + character.MaxHpPoints + character.MaxMpPoints + character.MaxWtPoints + character.AttrPoints;
        return sum == (character.Level - 1) * StatResetRules.PointsPerLevel;
    }

    public static bool LookValid(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        var type = LookChangeRules.BodyTypeOf(character);
        if (!CharacterTypeTable.InTable(type)) return false;
        if (LookChangeRules.HairOf(character, OccupationRules.LookStateOf(character)) > LastHair) return false;
        var mainGroup = (int)character.FType - 1;
        return StatResetRules.ValidGrowthWeights([character.PtsP, character.PtsM, character.PtsS, character.PtsC], mainGroup);
    }
}
