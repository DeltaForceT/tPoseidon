using tPoseidon.Core.Game.Skills;

namespace tPoseidon.Core.Game.Combat;

public static class AttackRestart
{
    public static bool Refused(bool hasSkillOwner, bool dead, int condition, bool puzzleHeld, bool targetValid) =>
        hasSkillOwner || dead || puzzleHeld || MonsterSkills.BlocksMovement(condition) || !targetValid;
}
