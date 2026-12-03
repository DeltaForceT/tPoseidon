using System.Buffers.Binary;
using System.Data.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.World;

public enum NewItemResult
{
    Dropped,
    Refused,
    Moved,
}

public readonly record struct NewItemOutcome(NewItemResult Result, ulong ItemUid = 0, ushort ItemIndex = 0, ulong LimitDate = 0);

public sealed class MyCampNewItem
{
    private const int UntimedYear = 2020;
    private const int NoLimitFromYear = 0x7F3;

    private readonly IMyCampStore _store;
    private readonly Action<string> _log;

    public MyCampNewItem(IMyCampStore store, Action<string> log)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public static ulong LimitFileTime(DateTimeOffset? limit)
    {
        if (limit is not { } value) return (ulong)new DateTime(UntimedYear, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
        var wall = value.ToLocalTime();
        return wall.Year >= NoLimitFromYear ? 0UL : ClientClock.FileTime(value);
    }

    public NewItemOutcome Move(PurchaseSeat seat, ReadOnlySpan<byte> payload)
    {
        switch (seat.Shell)
        {
            case PurchaseShell.CampShell:
                if (payload.Length < 2) return new NewItemOutcome(NewItemResult.Refused);
                if (BinaryPrimitives.ReadUInt16LittleEndian(payload) != seat.ObjectId) return new NewItemOutcome(NewItemResult.Dropped);
                if (payload.Length - 2 < 8) return new NewItemOutcome(NewItemResult.Refused);
                break;
            case PurchaseShell.PurchaseShop:
                if (payload.Length < 2 || BinaryPrimitives.ReadUInt16LittleEndian(payload) != seat.ObjectId) return new NewItemOutcome(NewItemResult.Dropped);
                if (!seat.CampLoaded) return new NewItemOutcome(NewItemResult.Dropped);
                if (payload.Length - 2 < 8) return new NewItemOutcome(NewItemResult.Refused);
                break;
            default:
                return new NewItemOutcome(NewItemResult.Dropped);
        }

        var uid = BinaryPrimitives.ReadUInt64LittleEndian(payload[2..]);
        try
        {
            var item = _store.FindItem(uid);
            if (item is null || item.AccountId != seat.AccountId || item.ItemWhere != MyCampItemWhere.New) return new NewItemOutcome(NewItemResult.Refused);
            if (_store.MoveNewToInventory(uid) is not { } moved) return new NewItemOutcome(NewItemResult.Refused);
            return new NewItemOutcome(NewItemResult.Moved, uid, (ushort)item.ItemIndex, LimitFileTime(moved.LimitDate));
        }
        catch (DbException ex)
        {
            _log($"[camp purchase] new item to inventory: database failed: {ex.Message}");
            return new NewItemOutcome(NewItemResult.Refused);
        }
    }
}
