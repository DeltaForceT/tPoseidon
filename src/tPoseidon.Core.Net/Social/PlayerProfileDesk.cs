using System.Globalization;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Guardian;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Progression;

namespace tPoseidon.Core.Net.Social;

public static class GameMasterProfileFrames
{
    public const ushort Profile = 0x1548;
    public const ushort ProfileOk = 0x1549;
    public const ushort ProfileFail = 0x154A;
    public const ushort ReportProfile = 0x72;
    public const ushort OrderProfile = 0x7A;
    public const int OrderLength = sizeof(ulong) + sizeof(byte) + sizeof(ulong) + sizeof(int) + sizeof(byte) + sizeof(int) + sizeof(int) + sizeof(ushort);
    public const int DoneLength = sizeof(byte) + sizeof(byte) + sizeof(long) + sizeof(ushort);
    public const long ValueUnknown = -1;

    public static byte[] ProfileOrderFor(ulong characterId, ProfileRequest request)
    {
        var w = new PacketWriter(OrderLength);
        w.WriteUInt64(characterId);
        w.WriteByte((byte)request.Op);
        w.WriteUInt64(request.Uid);
        w.WriteInt32(request.Id);
        w.WriteByte(request.ItemClass);
        w.WriteInt32(request.Value);
        w.WriteInt32(request.Extra);
        w.WriteUInt16(request.Count);
        return w.ToArray();
    }

    public static bool TryReadProfileOrder(ReadOnlySpan<byte> data, out ulong characterId, out ProfileRequest request)
    {
        characterId = 0;
        request = default;
        if (data.Length < OrderLength) return false;
        var r = new PacketReader(data);
        characterId = r.ReadUInt64();
        var op = r.ReadByte();
        if (!Enum.IsDefined((ProfileOp)op)) return false;
        var uid = r.ReadUInt64();
        var id = r.ReadInt32();
        var itemClass = r.ReadByte();
        var value = r.ReadInt32();
        var extra = r.ReadInt32();
        request = new ProfileRequest((ProfileOp)op, uid, id, itemClass, value, extra, r.ReadUInt16());
        return true;
    }

    public static byte[] ProfileDone(ProfileOp op, bool shown, long value, ushort count)
    {
        var w = new PacketWriter(DoneLength);
        w.WriteByte((byte)op);
        w.WriteByte(shown ? (byte)1 : (byte)0);
        w.WriteInt64(value);
        w.WriteUInt16(count);
        return w.ToArray();
    }

    public static bool TryReadProfileDone(ReadOnlySpan<byte> data, out ProfileOp op, out bool shown, out long value, out ushort count)
    {
        op = default;
        shown = false;
        value = 0;
        count = 0;
        if (data.Length < DoneLength) return false;
        var r = new PacketReader(data);
        op = (ProfileOp)r.ReadByte();
        shown = r.ReadByte() != 0;
        value = r.ReadInt64();
        count = r.ReadUInt16();
        return Enum.IsDefined(op);
    }
}

public sealed record ProfileCommand(ProfileOp Op, string Name, ProfileRequest Request, int GuardianType);

public sealed record ProfileItemInfo(byte ItemClass, int Type);

public sealed record ProfileBagItem(ulong Uid, int ItemIndex);

public sealed class PlayerProfileDesk
{
    public const int NameIndex = 1;

    private readonly Func<string, ulong?> _character;
    private readonly Func<ulong, ProfileRequest, ProfileResult> _run;
    private readonly Func<int, ProfileItemInfo?> _item;
    private readonly Func<int, int?> _skillHighest;
    private readonly Func<ulong, IReadOnlyList<ProfileBagItem>> _bag;
    private readonly GuardianGiftCatalog? _guardians;

    public PlayerProfileDesk(
        Func<string, ulong?> character,
        Func<ulong, ProfileRequest, ProfileResult> run,
        Func<int, ProfileItemInfo?> item,
        Func<int, int?> skillHighest,
        Func<ulong, IReadOnlyList<ProfileBagItem>> bag,
        GuardianGiftCatalog? guardians)
    {
        _character = character ?? throw new ArgumentNullException(nameof(character));
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _item = item ?? throw new ArgumentNullException(nameof(item));
        _skillHighest = skillHighest ?? throw new ArgumentNullException(nameof(skillHighest));
        _bag = bag ?? throw new ArgumentNullException(nameof(bag));
        _guardians = guardians;
    }

    public static ProfileCommand? Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count < 2 || arguments[NameIndex].Length == 0 || !ProfileRules.TryParseWord(arguments[0], out var op)) return null;
        var name = arguments[NameIndex];
        var numbers = new List<long>();
        foreach (var argument in arguments.Skip(2))
        {
            if (!long.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
            numbers.Add(number);
        }

        bool Fits(int count) => numbers.Count == count;
        ProfileCommand Make(ProfileRequest request, int guardianType = 0) => new(op, name, request, guardianType);
        switch (op)
        {
            case ProfileOp.LearnSkill when Fits(2) && numbers[0] is > 0 and <= ushort.MaxValue && numbers[1] is > 0 and <= byte.MaxValue:
                return Make(new ProfileRequest(op, 0, (int)numbers[0], 0, (int)numbers[1], 0, 0));
            case ProfileOp.ForgetSkill when Fits(1) && numbers[0] is > 0 and <= ushort.MaxValue:
                return Make(new ProfileRequest(op, 0, (int)numbers[0], 0, 0, 0, 0));
            case ProfileOp.Unequip or ProfileOp.DeleteWorn when Fits(1) && numbers[0] != 0:
                return Make(new ProfileRequest(op, (ulong)numbers[0], 0, 0, 0, 0, 0));
            case ProfileOp.Equip when Fits(3) && numbers[0] != 0 && numbers[1] > 0 && numbers[1] <= int.MaxValue && numbers[2] < EquipmentSlot.Count:
                return Make(new ProfileRequest(op, (ulong)numbers[0], (int)numbers[1], 0, (int)numbers[2], 0, 0));
            case ProfileOp.GiveWorn when Fits(2) && numbers[0] > 0 && numbers[0] <= int.MaxValue && numbers[1] < EquipmentSlot.Count:
                return Make(new ProfileRequest(op, 0, (int)numbers[0], 0, (int)numbers[1], 0, 0));
            case ProfileOp.TakeCard when Fits(3) && numbers[0] != 0 && numbers[1] > 0 && numbers[1] <= int.MaxValue && numbers[2] is > 0 and <= ushort.MaxValue:
                return Make(new ProfileRequest(op, (ulong)numbers[0], (int)numbers[1], 0, 0, 0, (ushort)numbers[2]));
            case ProfileOp.LowerLevel when Fits(1) && numbers[0] is > 0 and <= ushort.MaxValue:
                return Make(new ProfileRequest(op, 0, 0, 0, (int)numbers[0], 0, 0));
            case ProfileOp.LowerTmLevel when Fits(1) && numbers[0] <= TmLevelChart.LastLevel:
                return Make(new ProfileRequest(op, 0, 0, 0, (int)numbers[0], 0, 0));
            case ProfileOp.SortCards when Fits(0):
                return Make(new ProfileRequest(op, 0, 0, 0, 0, 0, 0));
            case ProfileOp.GuardianLevel or ProfileOp.GuardianPoints when Fits(2) && numbers[0] is > 0 and <= byte.MaxValue + 1 && numbers[1] <= int.MaxValue:
                return Make(new ProfileRequest(op, 0, 0, 0, (int)numbers[1], (int)numbers[0] - 1, 0));
            case ProfileOp.GuardianRune when Fits(4) && numbers[0] is > 0 and <= byte.MaxValue + 1 && numbers[1] is > 0 and <= ProfileRules.GuardianRuneSlots && numbers[2] <= int.MaxValue && numbers[3] <= short.MaxValue:
                return Make(new ProfileRequest(op, 0, (int)numbers[2], 0, (int)numbers[1] - 1, (int)numbers[0] - 1, 0), (int)numbers[3]);
            case ProfileOp.GuardianSkill when Fits(3) && numbers[0] is > 0 and <= byte.MaxValue + 1 && numbers[1] > 0 && numbers[1] <= int.MaxValue && numbers[2] <= ProfileRules.GuardianCardLevelMost:
                return Make(new ProfileRequest(op, 0, (int)numbers[1], 0, (int)numbers[2], (int)numbers[0] - 1, 0));
            default:
                return null;
        }
    }

    public static bool NeedsClient(ProfileOp op) => op is not (ProfileOp.GuardianLevel or ProfileOp.GuardianPoints or ProfileOp.GuardianRune or ProfileOp.GuardianSkill);

    public static bool Refreshes(ProfileOp op) => !NeedsClient(op);

    public ulong? Character(string name) => _character(name);

    public ProfileError? Check(ulong characterId, ProfileCommand command)
    {
        var request = command.Request;
        switch (command.Op)
        {
            case ProfileOp.LearnSkill:
                return _skillHighest(request.Id) is not { } highest ? ProfileError.NoSkill : request.Value > highest ? ProfileError.BadLevel : null;
            case ProfileOp.ForgetSkill:
                return _skillHighest(request.Id) is null ? ProfileError.NoSkill : null;
            case ProfileOp.Equip:
                return _item(request.Id) is { } held && SlotAllowed(held.Type, request.Value) ? null : ProfileError.BadSlot;
            case ProfileOp.GiveWorn:
                return _item(request.Id) is { } given && SlotAllowed(given.Type, request.Value) ? null : ProfileError.BadSlot;
            case ProfileOp.TakeCard:
                return _item(request.Id) is { } card && ProfileRules.IsCardType(card.Type) ? null : ProfileError.NoItem;
            case ProfileOp.GuardianRune:
                return RuneError(command);
            case ProfileOp.GuardianSkill:
                return request.Value == 0 || _guardians?.CardOf(request.Id) is not null ? null : ProfileError.UnknownCard;
            case ProfileOp.GuardianLevel:
                return request.Value is >= 1 and <= ProfileRules.GuardianHighestLevel ? null : ProfileError.BadLevel;
            case ProfileOp.GuardianPoints:
                return request.Value is >= 0 and <= ProfileRules.GuardianPointsMost ? null : ProfileError.BadLevel;
            case ProfileOp.LowerLevel:
                return request.Value >= LevelExpChart.FirstLevel ? null : ProfileError.BadLevel;
            case ProfileOp.LowerTmLevel:
                return request.Value is >= TmLevelChart.FirstLevel and <= TmLevelChart.LastLevel ? null : ProfileError.BadLevel;
            default:
                return null;
        }
    }

    public ProfileResult Run(ulong characterId, ProfileCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Check(characterId, command) is { } refusal) return ProfileResult.Refused(refusal);
        var request = command.Request;
        switch (command.Op)
        {
            case ProfileOp.GiveWorn:
                request = request with { ItemClass = _item(request.Id)?.ItemClass ?? 0 };
                break;
            case ProfileOp.SortCards:
                var cards = _bag(characterId)
                    .Where(entry => _item(entry.ItemIndex) is { } info && ProfileRules.IsCardType(info.Type))
                    .OrderBy(entry => entry.ItemIndex)
                    .ThenBy(entry => entry.Uid)
                    .Select(entry => entry.Uid)
                    .ToList();
                if (cards.Count == 0) return ProfileResult.Refused(ProfileError.NoItem);
                request = request with { Uids = cards };
                break;
            case ProfileOp.GuardianRune:
                var rune = request.Id == 0 ? null : _guardians?.RuneOf(request.Id);
                request = request with { ItemClass = rune is null ? (byte)0 : GuardianRuneRules.TypeOf(rune.SkillId), Count = (ushort)(rune?.Level ?? 0) };
                break;
            case ProfileOp.GuardianSkill:
                request = request with { ItemClass = request.Value == 0 ? (byte)0 : _guardians?.CardOf(request.Id)?.Group ?? 0 };
                break;
        }

        return _run(characterId, request);
    }

    public ProfileRequest OnlineRequest(ProfileCommand command)
    {
        var request = command.Request;
        return command.Op == ProfileOp.GiveWorn ? request with { ItemClass = _item(request.Id)?.ItemClass ?? 0 } : request;
    }

    private ProfileError? RuneError(ProfileCommand command)
    {
        var request = command.Request;
        if (request.Id == 0) return null;
        if (_guardians is null || _guardians.KindOf(command.GuardianType) is null) return ProfileError.NoGuardian;
        var fits = _guardians.DefaultRuneOf(command.GuardianType, request.Value) is { } own && own.SkillId == request.Id
            || _guardians.RunesForSlot(command.GuardianType, request.Value).Any(rune => rune.SkillId == request.Id);
        return fits ? null : ProfileError.UnknownRune;
    }

    public static bool SlotAllowed(int itemType, int slot)
    {
        var own = EquipmentRules.SlotOfType(itemType);
        if (own == EquipmentRules.NoSlot) return false;
        return slot == own || (own == EquipmentSlot.Accessory && EquipmentRules.IsAccessorySlot(slot));
    }
}

public static class PlayerProfileTexts
{
    public static string Done(ProfileOp op, bool shown, long value, ushort count)
    {
        var seen = shown ? "the player's client is refreshed" : op switch
        {
            ProfileOp.GuardianLevel or ProfileOp.GuardianPoints or ProfileOp.GuardianRune or ProfileOp.GuardianSkill => "the player sees it at the next login",
            _ => "the player sees it at the next login",
        };
        return op switch
        {
            ProfileOp.LearnSkill => $"skill taught at level {(value < 0 ? "as asked" : value.ToString(CultureInfo.InvariantCulture))}; {seen}",
            ProfileOp.ForgetSkill => $"skill removed; {seen}",
            ProfileOp.Unequip => $"worn item put back into the bag; {seen}",
            ProfileOp.DeleteWorn => $"worn item deleted; {seen}",
            ProfileOp.Equip => $"item worn; {seen}",
            ProfileOp.GiveWorn => $"item given and worn; {seen}",
            ProfileOp.TakeCard => $"removed {count} card(s); {seen}",
            ProfileOp.SortCards => $"cards sorted; {seen}",
            ProfileOp.GuardianLevel => $"guardian level changed; {seen}",
            ProfileOp.GuardianPoints => $"guardian skill points changed; {seen}",
            ProfileOp.GuardianRune => $"guardian rune changed; {seen}",
            ProfileOp.LowerLevel => $"level lowered to {value}; the player is logged out so the client reads the new level at the next login",
            ProfileOp.LowerTmLevel => $"TM level lowered to {value}; the player is logged out so the client reads the new TM level at the next login",
            _ => $"guardian skill changed; {seen}",
        };
    }

    public static string Refusal(ProfileError error) => error switch
    {
        ProfileError.NoCharacter => "there is no such character",
        ProfileError.NoItem => "that item is not there (or it is not of the right kind)",
        ProfileError.NoSkill => "the character does not have that skill, or the game data does not know it",
        ProfileError.BadLevel => "that level or count is not allowed",
        ProfileError.BadSlot => "that item does not belong in that slot",
        ProfileError.NoRoom => "there is no room in the bag for it",
        ProfileError.NoMaster => "the Master server did not answer",
        ProfileError.BadArguments => "the request is not valid",
        ProfileError.NotHere => "that is not possible here (or the character is not on a game server)",
        ProfileError.NoGuardian => "the character has no guardian in that slot",
        ProfileError.UnknownRune => "that rune does not fit that slot of that guardian",
        ProfileError.UnknownCard => "the game data has no such guardian skill card",
        ProfileError.TooMany => "a guardian holds at most eight skill cards",
        ProfileError.Busy => "the player is busy with another guardian or item change; try again",
        ProfileError.NotLower => "the character is not above that level (it only goes down)",
        ProfileError.NotHigher => "the character already has that skill at that level or higher; remove it first to lower it",
        _ => "the change could not be saved",
    };
}
