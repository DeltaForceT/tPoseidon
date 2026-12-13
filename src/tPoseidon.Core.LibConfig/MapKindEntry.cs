namespace tPoseidon.Core.LibConfig;

public enum InstanceKeyKind
{
    Shared,
    PerPlayer,
    Party,
    Guild,
    Couple,
}

public readonly record struct MapKindEntry(int Id, int Type, int Class, int Option = 0, int ParallelZoneType = 0, int WorldMapRegion = 0, int Group = 0)
{
    public const int PerPlayerInstanceZoneType = 1;
    public const int PartyInstanceZoneType = 2;
    public const int GuildInstanceZoneType = 3;
    public const int CoupleInstanceZoneType = 4;
    public const int ParallelClass = 2;
    public const int MonsterQuestGroup = 16;

    public const int TownType = 1;
    public const int SecondReturnType = 2;
    public const int NoReturnClass = 3;
    public const int NoReturnOnArrivalClass = 5;

    public const int LogoutToReturnMapOption = 0x4;
    public const int PostBoxClosedOption = 0x4;
    public static readonly int[] LogoutToReturnMapTypes = { 6, 8 };

    public const int NoRebirthItemOption = 0x20;

    public const int NoLoverMoveClass = 2;
    public const int NoLoverMoveOption = 0x100;

    private static readonly int[] NoRebirthItemTypes = { 7, 8, 9 };

    public bool IsReturnMapAtLogin => (Type == TownType || Type == SecondReturnType) && Class != NoReturnClass;

    public bool IsReturnMapOnArrival => IsReturnMapAtLogin && Class != NoReturnOnArrivalClass;

    public bool LogsOutToReturnMap =>
        Array.IndexOf(LogoutToReturnMapTypes, Type) >= 0 || Class == NoReturnClass || (Option & LogoutToReturnMapOption) != 0;

    public InstanceKeyKind KeyKind => Class != ParallelClass
        ? InstanceKeyKind.Shared
        : ParallelZoneType switch
        {
            PerPlayerInstanceZoneType => InstanceKeyKind.PerPlayer,
            PartyInstanceZoneType => InstanceKeyKind.Party,
            GuildInstanceZoneType => InstanceKeyKind.Guild,
            CoupleInstanceZoneType => InstanceKeyKind.Couple,
            _ => InstanceKeyKind.Shared,
        };

    public bool IsPerPlayerInstance => ParallelZoneType == PerPlayerInstanceZoneType;

    public bool IsPartyRoom => Class == ParallelClass && ParallelZoneType == PartyInstanceZoneType;

    public bool IsPerPlayerMonsterQuestRoom => Class == ParallelClass && Group == MonsterQuestGroup && IsPerPlayerInstance;

    public bool IsPerPlayerMonsterRoom => Class == ParallelClass && IsPerPlayerInstance;

    public bool RefillsMonsters => !(Class == ParallelClass && Group == MonsterQuestGroup);

    public bool RefillsBosses => RefillsMonsters && !IsPartyRoom;

    public bool AllowsLoverMove => Class != NoLoverMoveClass && (Option & NoLoverMoveOption) == 0;

    public bool AllowsRebirthItem =>
        Array.IndexOf(NoRebirthItemTypes, Type) < 0 && (Option & NoRebirthItemOption) == 0;
}
