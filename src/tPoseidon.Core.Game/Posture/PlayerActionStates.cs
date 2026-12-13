namespace tPoseidon.Core.Game.Posture;

public readonly record struct PlayerActivity(
    bool Dead = false,
    bool Casting = false,
    bool Digging = false,
    bool NpcShop = false,
    bool TradeInviting = false,
    PostureState Posture = PostureState.Standing,
    bool Warehouse = false,
    bool Bank = false,
    bool Compound = false,
    bool Exchange = false,
    bool Refine = false,
    bool Growth = false,
    bool ResetMix = false,
    bool ChargeTimer = false,
    bool PetReinforce = false,
    bool PetReinforceReset = false,
    bool CoupleSelect = false,
    bool MarriageExchange = false,
    bool SkillShop = false,
    bool Fortune = false,
    bool CardIdentify = false,
    bool DuelPrepare = false,
    bool ItemUseWait = false,
    bool PetWindow = false,
    bool InstantChat = false);

public readonly record struct ActionRefusal(ushort Opcode, byte[] Body);

public static class PlayerActionStates
{
    public const byte Idle = 0;
    public const byte Dead = 2;
    public const byte Dig = 3;
    public const byte NpcShopOpen = 5;
    public const byte ItemUseWaiting = 7;
    public const byte TradeInviting = 6;
    public const byte Sitting = 8;
    public const byte WarehouseOpen = 10;
    public const byte BankOpen = 0x0B;
    public const byte InstantChat = 0x0C;
    public const byte CompoundOpen = 0x0D;
    public const byte Casting = 0x0E;
    public const byte Lying = 0x0F;
    public const byte ExchangeOpen = 0x12;
    public const byte SkillShopOpen = 0x19;
    public const byte CampSeat = 0x1D;
    public const byte RefineOpen = 0x1E;
    public const byte GrowthOpen = 0x1F;
    public const byte ResetMixOpen = 0x20;
    public const byte ChargeTimerOpen = 0x21;
    public const byte PetWindowOpen = 0x24;
    public const byte PetReinforceOpen = 0x28;
    public const byte PetReinforceResetOpen = 0x29;
    public const byte FortuneOpen = 0x2A;
    public const byte CardIdentifyOpen = 0x30;
    public const byte CoupleSelectOpen = 0x31;
    public const byte DuelPrepare = 0x32;
    public const byte MarriageExchangeOpen = 0x33;

    private const ushort Walk = 0x18;
    private const ushort Op001D = 0x1D;
    private const ushort Pickup = 0x21;
    private const ushort DrillStart = 0x2C;
    private const ushort Rest = 0x40;
    private const ushort Equip = 0x51;
    private const ushort UidAction = 0x57;
    private const ushort TradeInvite = 0x5E;
    private const ushort Op0266 = 0x266;
    private const ushort HeadMessage = 0xB6;
    private const ushort CardBattleTitle = 0x13D;
    private const ushort Microphone = 0x320;

    private static readonly Dictionary<ushort, byte[]> SwallowedIn = new()
    {
        [Walk] = new byte[] { 2, 5, 7, 8, 12, 13, 15, 16, 17, 18, 25, 27, 28, 29, 30, 31, 32, 33, 40, 41, 42, 48, 49, 50, 51 },
        [Op001D] = new byte[] { 2, 8, 12, 13, 15, 18, 29, 35, 48, 49, 50, 51 },
        [Pickup] = new byte[] { 2, 8, 12, 13, 15, 18, 27, 28, 29, 48, 49, 50, 51 },
        [DrillStart] = new byte[] { 2, 3, 8, 13, 15, 18, 29, 48, 49, 50, 51 },
        [Rest] = new byte[] { 2, 5, 6, 7, 9, 10, 11, 12, 14, 21, 25, 26, 27, 28, 30, 31, 32, 33, 40, 41, 42 },
        [Equip] = new byte[] { 30, 31, 32, 33, 40, 41 },
        [UidAction] = new byte[] { 2 },
        [TradeInvite] = new byte[] { 16, 17, 51 },
        [Op0266] = new byte[] { 8, 15 },
    };

    public static byte OfStorage(bool warehouseOpen, bool bankOpen) => warehouseOpen ? WarehouseOpen : bankOpen ? BankOpen : Idle;

    public static byte Of(PlayerActivity activity)
    {
        if (activity.Dead) return Dead;
        if (activity.InstantChat) return InstantChat;
        if (activity.Casting) return Casting;
        if (activity.ItemUseWait) return ItemUseWaiting;
        if (activity.Digging) return Dig;
        if (activity.TradeInviting) return TradeInviting;
        if (activity.NpcShop) return NpcShopOpen;
        if (activity.Warehouse) return WarehouseOpen;
        if (activity.Bank) return BankOpen;
        if (activity.Compound) return CompoundOpen;
        if (activity.Exchange) return ExchangeOpen;
        if (activity.Refine) return RefineOpen;
        if (activity.Growth) return GrowthOpen;
        if (activity.ResetMix) return ResetMixOpen;
        if (activity.ChargeTimer) return ChargeTimerOpen;
        if (activity.PetReinforce) return PetReinforceOpen;
        if (activity.PetReinforceReset) return PetReinforceResetOpen;
        if (activity.PetWindow) return PetWindowOpen;
        if (activity.CoupleSelect) return CoupleSelectOpen;
        if (activity.MarriageExchange) return MarriageExchangeOpen;
        if (activity.DuelPrepare) return DuelPrepare;
        if (activity.CardIdentify) return CardIdentifyOpen;
        if (activity.Fortune) return FortuneOpen;
        if (activity.SkillShop) return SkillShopOpen;
        return activity.Posture switch
        {
            PostureState.Sitting => Sitting,
            PostureState.Lying => Lying,
            PostureState.CampSeat => CampSeat,
            _ => Idle,
        };
    }

    private static readonly Dictionary<ushort, byte[]> HandledOnlyIn = new()
    {
        [HeadMessage] = new byte[] { Idle, Sitting, Lying },
        [CardBattleTitle] = new byte[] { Idle },
        [Microphone] = new byte[] { Idle, Sitting, Lying },
    };

    private static readonly Dictionary<ushort, ActionRefusal> InstantChatRefusals = new()
    {
        [DrillStart] = new ActionRefusal(0x002E, Array.Empty<byte>()),
        [0x0043] = new ActionRefusal(0x0045, Array.Empty<byte>()),
        [0x0046] = new ActionRefusal(0x00E1, Array.Empty<byte>()),
        [UidAction] = new ActionRefusal(0x005A, Array.Empty<byte>()),
        [0x0058] = new ActionRefusal(0x005A, Array.Empty<byte>()),
        [0x0108] = new ActionRefusal(0x005A, Array.Empty<byte>()),
        [TradeInvite] = new ActionRefusal(0x0060, Array.Empty<byte>()),
        [0x006F] = new ActionRefusal(0x0071, Array.Empty<byte>()),
        [0x00EE] = new ActionRefusal(0x00EF, new byte[] { 0, 0 }),
        [0x0112] = new ActionRefusal(0x0114, Array.Empty<byte>()),
        [0x0115] = new ActionRefusal(0x0117, Array.Empty<byte>()),
    };

    public static ActionRefusal? RefusalIn(byte state, ushort opcode) =>
        state == InstantChat && InstantChatRefusals.TryGetValue(opcode, out var refusal) ? refusal : null;

    public static bool Swallows(ushort opcode, byte state) =>
        (SwallowedIn.TryGetValue(opcode, out var states) && Array.IndexOf(states, state) >= 0)
        || (HandledOnlyIn.TryGetValue(opcode, out var allowed) && Array.IndexOf(allowed, state) < 0);

    public static bool SwallowsRest(byte state) => Swallows(Rest, state);
}
