using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.World;

public sealed record RuneEquipRequest(Item Item, RuneSkillInfoEntry Rune, int Slot);

public enum RuneEquipStatus
{
    Refused,
    Cancelled,
    Equipped,
}

public sealed record RuneEquipOutcome(RuneEquipStatus Status, ulong GuardianUid = 0, GuardianSkill? Rune = null)
{
    public static RuneEquipOutcome Refused { get; } = new(RuneEquipStatus.Refused);

    public static RuneEquipOutcome Cancelled { get; } = new(RuneEquipStatus.Cancelled);
}
