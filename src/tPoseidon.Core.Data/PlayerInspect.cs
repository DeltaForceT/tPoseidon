namespace tPoseidon.Core.Data;

public enum InspectPlace : byte
{
    Bag = 0,
    Warehouse = 1,
    Bank = 2,
}

public enum InspectOp : byte
{
    RemoveItem = 1,
    GiveItem = 2,
    Sort = 3,
    Galders = 4,
}

public enum InspectError : byte
{
    None = 0,
    NoCharacter = 1,
    NoItem = 2,
    BadCount = 3,
    NoRoom = 4,
    StoreFailed = 5,
    NoMaster = 6,
    BadArguments = 7,
    NotHere = 8,
}

public readonly record struct InspectRequest(InspectOp Op, InspectPlace Place, ulong ItemUid, int ItemIndex, byte ItemClass, bool Stackable, ushort Count, long Amount);

public readonly record struct InspectResult(InspectError Error, long Value, ushort Count)
{
    public bool Ok => Error == InspectError.None;

    public static InspectResult Done(long value, ushort count = 0) => new(InspectError.None, value, count);

    public static InspectResult Refused(InspectError error) => new(error, 0, 0);
}

public static class InspectPlaces
{
    public static readonly byte[] WarehouseKinds = [2, 21, 22, 23, 24, 25, 26, 27, 28, 29];

    public static bool TryParse(string text, out InspectPlace place)
    {
        ArgumentNullException.ThrowIfNull(text);
        switch (text.Trim().ToLowerInvariant())
        {
            case "bag":
            case "inventory":
                place = InspectPlace.Bag;
                return true;
            case "warehouse":
            case "storage":
                place = InspectPlace.Warehouse;
                return true;
            case "bank":
                place = InspectPlace.Bank;
                return true;
            default:
                place = default;
                return false;
        }
    }

    public static string Word(InspectPlace place) => place switch
    {
        InspectPlace.Bag => "bag",
        InspectPlace.Warehouse => "warehouse",
        _ => "bank",
    };
}

public interface ICharacterMoneyStore
{
    long? AdjustMoney(ulong characterId, long delta, long limit);
}
