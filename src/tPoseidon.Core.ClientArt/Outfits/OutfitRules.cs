namespace tPoseidon.Core.ClientArt.Outfits;

public enum OutfitAction
{
    Stand,
    Walk,
    Run,
    Sit,
    Glad,
}

public static class OutfitRules
{
    public const int PartCount = 10;
    public const int CharacterTypes = 27;
    public const uint EveryCharacter = (1u << CharacterTypes) - 1;
    public const int SpeciesCount = 9;
    public const int DirectionCount = 8;
    public const int FrontDirection = 4;
    public const int HairColors = 21;
    public const int HatSlot = 0;
    public const int EarSlot = 5;
    public const int TailSlot = 6;
    public const int Weapon = 2;
    public const int Hat = 3;
    public const int Shoes = 5;
    public const int Shield = 8;
    public const int Ear = 17;
    public const int Tail = 18;
    public const int Top = 19;
    public const int Bottom = 20;
    public const int Jacket = 21;
    public const int Belt = 22;
    public const int HeadSide = 23;
    public const int Head = 24;
    public const int Face = 25;
    public const int Gloves = 26;
    public const int Socks = 27;
    public const int Cape = 34;
    private const int BearSpecies = 9;
    private const int FirstCostumeSlot = 10;

    private static readonly string[] Directions = ["위", "대각오른쪽뒤", "오른쪽", "대각오른쪽앞", "아래", "대각왼쪽앞", "왼쪽", "대각왼쪽뒤"];

    public static IReadOnlyList<int> DyedTypes { get; } = [Top, Jacket, Bottom, Belt, Gloves, Shoes, HeadSide];

    public static IReadOnlyList<int> DrawnTypes { get; } = [Hat, Head, Face, Cape, Weapon, Shield];

    public static bool IsDyed(int type) => DyedTypes.Contains(type);

    public static bool IsDrawn(int type) => DrawnTypes.Contains(type);

    public static int SlotOf(int type) => type switch
    {
        Weapon => 1,
        Hat => HatSlot,
        Shield => 2,
        Ear => EarSlot,
        Tail => TailSlot,
        Shoes => 18,
        >= Top and <= Gloves => FirstCostumeSlot + type - Top,
        Socks => 19,
        Cape => 21,
        _ => -1,
    };

    public static int PartOf(int type) => type switch
    {
        Shoes => 8,
        >= Top and <= HeadSide => type - Top,
        Head => 5,
        Face => 6,
        Gloves => 7,
        Socks => 9,
        _ => -1,
    };

    public static int SpeciesOf(int characterType) => (characterType - 1) % SpeciesCount + 1;

    public static int TierOf(int characterType) => (characterType - 1) / SpeciesCount + 1;

    public static int TypeOf(int species, int tier) => (tier - 1) * SpeciesCount + species;

    public static bool Fits(uint flags, int characterType) => flags == 0 || (flags & (1u << (characterType - 1))) != 0;

    public static bool HidesEars(uint mask, int characterType) => (mask & (1u << (characterType - 1))) != 0;

    public static string BodyStem(int characterType)
    {
        var species = SpeciesOf(characterType);
        var tier = TierOf(characterType);
        var number = species == BearSpecies ? 99 + tier : (tier - 1) * (SpeciesCount - 1) + species;
        return "chr" + number.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static int EarItem(int characterType) => SpeciesOf(characterType) is BearSpecies ? 6932 : 6899 + SpeciesOf(characterType);

    public static int TailItem(int characterType) => SpeciesOf(characterType) is BearSpecies ? 6982 : 6949 + SpeciesOf(characterType);

    public static int? TurnOf(string animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var direction = Array.IndexOf(Directions, animation[(animation.LastIndexOf('_') + 1)..]);
        return direction < 0 ? null : (direction - FrontDirection) * 45;
    }

    public static OutfitAction? ActionOf(string animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var split = animation.LastIndexOf('_');
        foreach (var action in Enum.GetValues<OutfitAction>())
        {
            if (split > 0 && animation.AsSpan(0, split).SequenceEqual(NameOf(action))) return action;
        }

        return null;
    }

    public static string AnimationName(OutfitAction action, int direction) => NameOf(action) + "_" + Directions[((direction % DirectionCount) + DirectionCount) % DirectionCount];

    private static string NameOf(OutfitAction action) => action switch
    {
        OutfitAction.Walk => "걷기",
        OutfitAction.Run => "달리기",
        OutfitAction.Sit => "앉기",
        OutfitAction.Glad => "기뻐하기",
        _ => "서있기",
    };
}
