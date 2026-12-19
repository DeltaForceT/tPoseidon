using tPoseidon.Core.Data;

namespace tPoseidon.Core.Game.Progression;

public sealed record LoweredLevel(ushort Level, short[] StatPoints, ushort BonusPoints);

public readonly record struct LoweredTmLevel(ushort TmLevel, ushort TmPoint);

public static class LevelLowering
{
    public static LoweredLevel? Level(int level, IReadOnlyList<short> statPoints, int bonusPoints, IReadOnlyList<short> weights, int target)
    {
        ArgumentNullException.ThrowIfNull(statPoints);
        ArgumentNullException.ThrowIfNull(weights);
        if (target < LevelExpChart.FirstLevel || target >= level) return null;
        var points = statPoints.ToArray();
        StatGrowth.Lower(points, weights, level - target);
        var bonus = (ushort)Math.Clamp(bonusPoints - StatGrowth.BonusPointsPerLevel * (level - target), 0, ushort.MaxValue);
        return new LoweredLevel((ushort)target, points, bonus);
    }

    public static LoweredTmLevel? TmLevel(int tmLevel, int tmPoint, int target)
    {
        if (target < TmLevelChart.FirstLevel || target >= tmLevel) return null;
        return new LoweredTmLevel((ushort)target, (ushort)Math.Max(0, tmPoint - (tmLevel - target)));
    }

    public static IReadOnlyList<short> WeightsOf(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        return StatGrowth.WeightsInUse(
            new short[] { character.PtsP, character.PtsM, character.PtsS, character.PtsC },
            StatGrowth.TypeIndexOf(character.FType));
    }

    public static CharacterStatsSnapshot Snapshot(Character character, ushort level, ulong exp, short[] statPoints, ushort bonusPoints, ushort tmLevel, long tmExp, ushort tmPoint)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(statPoints);
        return new CharacterStatsSnapshot
        {
            CurrentHp = character.CurrentHp,
            CurrentMp = character.CurrentMp,
            Level = level,
            Exp = exp,
            Money = character.Money,
            TmExp = tmExp,
            TmLevel = tmLevel,
            TmPoint = tmPoint,
            ApPoints = (ushort)statPoints[StatusValueChart.Ap],
            AcPoints = (ushort)statPoints[StatusValueChart.Ac],
            DxPoints = (ushort)statPoints[StatusValueChart.Dx],
            MaPoints = (ushort)statPoints[StatusValueChart.Ma],
            MdPoints = (ushort)statPoints[StatusValueChart.Md],
            DaPoints = (ushort)statPoints[StatusValueChart.Da],
            LkPoints = (ushort)statPoints[StatusValueChart.Lk],
            DpPoints = (ushort)statPoints[StatusValueChart.Dp],
            HvPoints = (ushort)statPoints[StatusValueChart.Hv],
            MaxHpPoints = (ushort)statPoints[StatusValueChart.Hp],
            MaxMpPoints = (ushort)statPoints[StatusValueChart.Mp],
            MaxWtPoints = (ushort)statPoints[StatusValueChart.Wt],
            AttrPoints = bonusPoints,
            TmLevelPower = character.TmLevelPower,
            TmLevelMagic = character.TmLevelMagic,
            TmLevelSense = character.TmLevelSense,
            TmLevelCharm = character.TmLevelCharm,
        };
    }
}
