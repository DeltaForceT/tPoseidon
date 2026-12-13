using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Skills;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Combat;

public static class MonsterElements
{
    public const int ResistCount = 10;
    public const int PhysicalIndex = 9;

    private const int FullPercent = 100;

    public static IReadOnlyList<int> AttackShares(MonsterParamEntry definition, int scalePercent)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var shares = new int[ElementalAttack.SlotCount];
        var slot = definition.PropertyType - 1;
        if (definition.PropertyType != 0 && (uint)slot < (uint)shares.Length) shares[slot] = Scaled(definition.PropertyRatio, scalePercent, 0);
        return shares;
    }

    public static IReadOnlyList<int> Resists(MonsterParamEntry definition, int scalePercent, Func<int, int> lossOf)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(lossOf);
        var resists = new int[ResistCount];
        var elements = new[]
        {
            (definition.FireR, 1), (definition.WaterR, 2), (definition.WindR, 4), (definition.EarthR, 8), (definition.ElecR, 0x10),
            (definition.LightR, 0x20), (definition.DarkR, 0x40), (definition.NoPropR, 0x80), (definition.GunR, 0x100),
        };
        for (var index = 0; index < elements.Length; index++)
        {
            resists[index] = Scaled(elements[index].Item1, scalePercent, -lossOf(elements[index].Item2));
        }
        resists[PhysicalIndex] = Scaled(definition.PhysicalR, scalePercent, -lossOf(0));
        return resists;
    }

    public static int ResistTotal(MonsterParamEntry definition, MonsterEntity monster, int element)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(monster);
        return Scaled(SkillActions.ResistOf(definition, element), monster.StatScalePercent, -monster.ResistLoss(element));
    }

    public static int ResistIndexOf(int element) => element switch
    {
        0 => PhysicalIndex,
        1 => 0,
        2 => 1,
        4 => 2,
        8 => 3,
        0x10 => 4,
        0x20 => 5,
        0x40 => 6,
        0x80 => 7,
        0x100 => 8,
        _ => -1,
    };

    private static int Scaled(int value, int scalePercent, int bonus)
    {
        var factor = (double)(float)(scalePercent / (double)FullPercent);
        return (int)(value * factor + bonus);
    }
}
