using tPoseidon.Core.Game.Progression;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.JumpUp;

public enum JumpUpVerdict
{
    Allowed = 1,
    BelowMinimum = 2,
    AboveMaximum = 3,
    AlreadyJumped = 4,
    QuestActive = 5,
}

public static class JumpUpRules
{
    public const int FunctionCheck = 260;
    public const int FunctionJump = 261;

    public static JumpUpVerdict Check(JumpUpInfo info, int level, int highestLevelOfAccount, bool alreadyJumped, bool questActive)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (level > info.MaxLevel) return JumpUpVerdict.AboveMaximum;
        if (Math.Max(level, highestLevelOfAccount) < info.MinLevel) return JumpUpVerdict.BelowMinimum;
        if (alreadyJumped) return JumpUpVerdict.AlreadyJumped;
        if (questActive) return JumpUpVerdict.QuestActive;
        return JumpUpVerdict.Allowed;
    }

    public static long TmExpToReach(TmLevelChart chart, int tmLevel, long tmExp, int target)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (target <= tmLevel) return 0;
        long needed = -tmExp;
        for (var level = tmLevel; level < target; level++)
        {
            var next = chart.NextTmExp(level);
            if (next < 1) return 0;
            needed += next;
        }
        return Math.Max(needed, 0L);
    }
}
