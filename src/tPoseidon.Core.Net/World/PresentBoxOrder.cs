namespace tPoseidon.Core.Net.World;

public sealed record PresentBoxGrant(uint ItemId, byte ItemClass, ushort Count, int PeriodMinutes, ulong JoinUid);

public sealed record PresentBoxOrder(
    ushort Zone,
    ushort Entity,
    ulong BoxUid,
    uint BoxItemId,
    byte BoxClass,
    IReadOnlyList<PresentBoxGrant> Grants);

public sealed record PresentBoxResult(ushort Zone, ushort Entity, IReadOnlyList<BagOperation> Operations);
