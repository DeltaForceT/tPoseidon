namespace tPoseidon.Core.Game.Skills.Effects;

public static class WarpEffectFilter
{
    public const int ClearedInTownOption = 0x2;
    public const int ClearedInFieldOption = 0x800;
    public const int TownMapType = 1;
    public const int FieldMapType = 3;
    public const int IndoorTownMapType = 5;
    public const int ClearedFieldMapType = 10;
    public const int HeldBackMapType = 6;

    public static bool Discards(int skillOption, int destinationMapType)
    {
        if ((skillOption & ClearedInTownOption) != 0 && destinationMapType is TownMapType or IndoorTownMapType) return true;
        if ((skillOption & SkillDefinition.NotInTownOption) != 0 && destinationMapType is TownMapType or IndoorTownMapType or HeldBackMapType) return true;
        return (skillOption & ClearedInFieldOption) != 0 && destinationMapType is FieldMapType or ClearedFieldMapType;
    }
}
