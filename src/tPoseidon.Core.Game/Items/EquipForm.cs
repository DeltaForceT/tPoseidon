namespace tPoseidon.Core.Game.Items;

public enum EquipForm
{
    Normal,
    Disguised,
    Transformed,
}

public static class EquipFormRules
{
    public const byte TransformedNotice = 7;
    public const byte DisguisedNotice = 0x11;
    public const int DisguisedWearableType = 0x0D;

    public static EquipForm Of(bool disguised, bool transformed) =>
        disguised ? EquipForm.Disguised : transformed ? EquipForm.Transformed : EquipForm.Normal;

    public static byte? RefusalNotice(EquipForm form, int itemType) => form switch
    {
        EquipForm.Transformed => TransformedNotice,
        EquipForm.Disguised when itemType != DisguisedWearableType => DisguisedNotice,
        _ => null,
    };
}
