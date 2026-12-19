using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Progression;

public static class StatGrowth
{
    public const int GroupCount = 4;
    public const int StatsPerGroup = 3;
    public const int WeightTotal = 10;
    public const int BonusPointsPerLevel = 4;

    private const int GrowthScale = 10;

    private static WeightSet _weights = WeightSet.Default();

    private sealed record WeightSet(short[][] ByType, short[] Others)
    {
        public static WeightSet Default() => new([.. JobGrowthWeights.Defaults.Select(row => (short[])row.Clone())], [.. JobGrowthWeights.Others]);
    }

    public static void Replace(IReadOnlyList<short[]> byType, IReadOnlyList<short> others)
    {
        ArgumentNullException.ThrowIfNull(byType);
        ArgumentNullException.ThrowIfNull(others);
        if (byType.Count != JobGrowthWeights.Defaults.Count || others.Count != GroupCount || byType.Any(row => row.Length != GroupCount))
        {
            throw new ArgumentException($"Growth weights need {JobGrowthWeights.Defaults.Count} types of {GroupCount} groups.", nameof(byType));
        }

        Volatile.Write(ref _weights, new WeightSet([.. byType.Select(row => (short[])row.Clone())], [.. others]));
    }

    public static void Restore() => Volatile.Write(ref _weights, WeightSet.Default());

    public static int TypeIndexOf(FType type) => (byte)type - 1;

    public static IReadOnlyList<short> WeightsOfType(int type)
    {
        var set = Volatile.Read(ref _weights);
        return type >= 0 && type < set.ByType.Length ? set.ByType[type] : set.Others;
    }

    public static IReadOnlyList<short> WeightsInUse(IReadOnlyList<short> own, int type)
    {
        ArgumentNullException.ThrowIfNull(own);
        if (own.Count != GroupCount)
        {
            throw new ArgumentException($"A character has {GroupCount} growth weights, got {own.Count}.", nameof(own));
        }
        var total = 0;
        foreach (var weight in own) total += weight;
        return total == WeightTotal ? own : WeightsOfType(type);
    }

    public static void Lower(short[] statPoints, IReadOnlyList<short> weights, int levels)
    {
        ArgumentNullException.ThrowIfNull(statPoints);
        ArgumentNullException.ThrowIfNull(weights);
        if (statPoints.Length != GroupCount * StatsPerGroup)
        {
            throw new ArgumentException(
                $"A character has {GroupCount * StatsPerGroup} stats, got {statPoints.Length}.", nameof(statPoints));
        }
        var scaledLevels = levels * GrowthScale;
        for (var group = 0; group < GroupCount; group++)
        {
            var step = Math.Clamp(weights[group] * scaledLevels / GrowthScale, short.MinValue, short.MaxValue);
            for (var stat = 0; stat < StatsPerGroup; stat++)
            {
                var at = group * StatsPerGroup + stat;
                statPoints[at] = (short)Math.Clamp(statPoints[at] - step, 0, short.MaxValue);
            }
        }
    }

    public static void Raise(short[] statPoints, IReadOnlyList<short> weights, int levels)
    {
        ArgumentNullException.ThrowIfNull(statPoints);
        ArgumentNullException.ThrowIfNull(weights);
        if (statPoints.Length != GroupCount * StatsPerGroup)
        {
            throw new ArgumentException(
                $"A character has {GroupCount * StatsPerGroup} stats, got {statPoints.Length}.", nameof(statPoints));
        }
        var scaledLevels = levels * GrowthScale;
        for (var group = 0; group < GroupCount; group++)
        {
            var step = Math.Clamp(weights[group] * scaledLevels / GrowthScale, short.MinValue, short.MaxValue);
            for (var stat = 0; stat < StatsPerGroup; stat++)
            {
                var at = group * StatsPerGroup + stat;
                statPoints[at] = (short)Math.Clamp(statPoints[at] + step, short.MinValue, short.MaxValue);
            }
        }
    }
}
