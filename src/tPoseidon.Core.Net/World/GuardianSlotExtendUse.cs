namespace tPoseidon.Core.Net.World;

public enum SlotExtendStatus
{
    Refused,
    Cancelled,
    Extended,
}

public sealed record SlotExtendOutcome(SlotExtendStatus Status, uint NewSlotMax = 0, BagOperation? ItemChange = null)
{
    public static SlotExtendOutcome Refused { get; } = new(SlotExtendStatus.Refused);

    public static SlotExtendOutcome Cancelled { get; } = new(SlotExtendStatus.Cancelled);
}
