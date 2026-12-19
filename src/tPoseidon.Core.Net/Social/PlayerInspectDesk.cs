using System.Globalization;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.Social;

public sealed record InspectCommand(InspectOp Op, string Name, InspectPlace Place, ulong ItemUid, int ItemIndex, ushort Count, long Amount);

public sealed record InspectItemInfo(byte ItemClass, bool Stackable);

public sealed class PlayerInspectDesk
{
    public const string TakeWord = "take-item";
    public const string GiveWord = "give-item";
    public const string SortWord = "sort";
    public const string GaldersWord = "galders";
    public const int NameIndex = 1;
    public const int PlaceIndex = 2;

    private readonly Func<string, ulong?> _character;
    private readonly Func<ulong, InspectRequest, InspectResult> _run;
    private readonly Func<int, InspectItemInfo?> _item;

    public PlayerInspectDesk(Func<string, ulong?> character, Func<ulong, InspectRequest, InspectResult> run, Func<int, InspectItemInfo?> item)
    {
        _character = character ?? throw new ArgumentNullException(nameof(character));
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _item = item ?? throw new ArgumentNullException(nameof(item));
    }

    public static InspectCommand? Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count < 3 || arguments[NameIndex].Length == 0 || !InspectPlaces.TryParse(arguments[PlaceIndex], out var place)) return null;
        var name = arguments[NameIndex];
        switch (arguments[0])
        {
            case TakeWord when arguments.Count == 5 && ulong.TryParse(arguments[3], NumberStyles.None, CultureInfo.InvariantCulture, out var uid)
                && ushort.TryParse(arguments[4], NumberStyles.None, CultureInfo.InvariantCulture, out var takeCount) && takeCount != 0:
                return new InspectCommand(InspectOp.RemoveItem, name, place, uid, 0, takeCount, 0);
            case GiveWord when arguments.Count == 5 && int.TryParse(arguments[3], NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index > 0
                && ushort.TryParse(arguments[4], NumberStyles.None, CultureInfo.InvariantCulture, out var giveCount) && giveCount != 0:
                return new InspectCommand(InspectOp.GiveItem, name, place, 0, index, giveCount, 0);
            case SortWord when arguments.Count == 3 && place != InspectPlace.Bag:
                return new InspectCommand(InspectOp.Sort, name, place, 0, 0, 0, 0);
            case GaldersWord when arguments.Count == 4 && place != InspectPlace.Warehouse
                && long.TryParse(arguments[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount) && amount != 0:
                return new InspectCommand(InspectOp.Galders, name, place, 0, 0, 0, amount);
            default:
                return null;
        }
    }

    public static bool NeedsClient(InspectCommand command) =>
        command.Place == InspectPlace.Bag && command.Op is InspectOp.RemoveItem or InspectOp.GiveItem or InspectOp.Galders;

    public ulong? Character(string name) => _character(name);

    public InspectResult Run(ulong characterId, InspectCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var info = command.Op == InspectOp.GiveItem ? _item(command.ItemIndex) : null;
        if (command.Op == InspectOp.GiveItem && info is null) return InspectResult.Refused(InspectError.NoItem);
        return _run(characterId, new InspectRequest(command.Op, command.Place, command.ItemUid, command.ItemIndex, info?.ItemClass ?? 0, info?.Stackable ?? false, command.Count, command.Amount));
    }

    public static InspectRequest OnlineRequest(InspectCommand command) =>
        new(command.Op, command.Place, command.ItemUid, command.ItemIndex, 0, false, command.Count, command.Amount);

    public bool KnowsItem(int itemIndex) => _item(itemIndex) is not null;
}

public static class PlayerInspectTexts
{
    public static string Done(InspectOp op, InspectPlace place, bool shown, long value, ushort count)
    {
        var where = InspectPlaces.Word(place);
        var seen = shown ? "the player's client is refreshed" : place == InspectPlace.Bag ? "the player sees it at the next login" : "the player sees it the next time it is opened";
        return op switch
        {
            InspectOp.RemoveItem => $"removed {count} from the {where}; {seen}",
            InspectOp.GiveItem => $"gave {count} to the {where}; {seen}",
            InspectOp.Sort => $"tidied the {where} ({value} items); {seen}",
            _ => value < 0
                ? $"{where} galders changed; {seen}"
                : $"{where} galders are now {value.ToString("N0", CultureInfo.InvariantCulture)}; {seen}",
        };
    }

    public static string Refusal(InspectError error) => error switch
    {
        InspectError.NoCharacter => "there is no such character",
        InspectError.NoItem => "that item is not there (or the game data does not know it)",
        InspectError.BadCount => "that count or amount is not allowed",
        InspectError.NoRoom => "there is no room for it",
        InspectError.NoMaster => "the Master server did not answer",
        InspectError.BadArguments => "the request is not valid",
        InspectError.NotHere => "that is not possible here (or the character is not on a game server)",
        _ => "the change could not be saved",
    };
}
