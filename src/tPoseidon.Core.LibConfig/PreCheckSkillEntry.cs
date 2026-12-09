namespace tPoseidon.Core.LibConfig;

public readonly record struct PreCheckSkillSlot(int SkillId, short Level, short Yes, short No);

public sealed record PreCheckSkillEntry(int Id, int Operation, IReadOnlyList<PreCheckSkillSlot> Slots)
{
    public const int SlotCount = 10;
}
