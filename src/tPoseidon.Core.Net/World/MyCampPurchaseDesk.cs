using System.Buffers.Binary;
using System.Data.Common;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.World;

public enum PurchaseShell
{
    None,
    PurchaseShop,
    CampShell,
}

public readonly record struct PurchaseSeat(PurchaseShell Shell, ulong CharacterId, uint AccountId, ushort ObjectId, bool CampLoaded);

public sealed class MyCampPurchaseDesk
{
    private readonly IMyCampStore _store;
    private readonly Action<string> _log;
    private readonly Dictionary<ulong, DateTimeOffset> _popupTimes = new();
    private readonly HashSet<ulong> _pending = new();
    private readonly object _gate = new();

    public MyCampPurchaseDesk(IMyCampStore store, Action<string> log)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public DateTimeOffset? PopupTime(ulong characterId)
    {
        lock (_gate) return _popupTimes.TryGetValue(characterId, out var time) ? time : null;
    }

    public void Forget(ulong characterId)
    {
        lock (_gate)
        {
            _popupTimes.Remove(characterId);
            _pending.Remove(characterId);
        }
    }

    public async Task PrepareAsync(PurchaseSeat seat, ReadOnlyMemory<byte> payload, Func<Opcode, byte[], Task> send)
    {
        ArgumentNullException.ThrowIfNull(send);
        if (seat.Shell == PurchaseShell.None) return;
        if (seat.Shell == PurchaseShell.PurchaseShop)
        {
            if (!ObjectMatches(seat, payload.Span))
            {
                _log("[camp purchase] prepare: player not found in the purchase shop");
                return;
            }
        }

        if (!seat.CampLoaded)
        {
            _log("[camp purchase] prepare: camp data not loaded");
            await send((Opcode)CampPurchaseFrames.PrepareFailed, []).ConfigureAwait(false);
            return;
        }

        lock (_gate)
        {
            if (!_pending.Add(seat.CharacterId)) return;
        }

        try
        {
            DateTimeOffset clock;
            try
            {
                clock = await Task.Run(_store.ReadClock).ConfigureAwait(false);
            }
            catch (DbException ex)
            {
                _log($"[camp purchase] prepare: database clock failed: {ex.Message}");
                await send((Opcode)CampPurchaseFrames.PrepareFailed, []).ConfigureAwait(false);
                return;
            }

            lock (_gate) _popupTimes[seat.CharacterId] = SmallDateTime.Round(clock);
            await send((Opcode)CampPurchaseFrames.PrepareOk, []).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate) _pending.Remove(seat.CharacterId);
        }
    }

    public async Task LatestBoughtAsync(PurchaseSeat seat, ReadOnlyMemory<byte> payload, Func<Opcode, byte[], Task> send)
    {
        ArgumentNullException.ThrowIfNull(send);
        if (seat.Shell != PurchaseShell.PurchaseShop) return;
        var request = payload.ToArray();
        if (!ObjectMatches(seat, request))
        {
            _log("[camp purchase] latest bought: player not found in the purchase shop");
            return;
        }

        if (!seat.CampLoaded || RequestedCount(request) == 0)
        {
            await send((Opcode)CampPurchaseFrames.LatestBoughtEmpty, []).ConfigureAwait(false);
            return;
        }

        if (PopupTime(seat.CharacterId) is not { } popup)
        {
            _log("[camp purchase] latest bought: no popup time was prepared");
            await send((Opcode)CampPurchaseFrames.LatestBoughtEmpty, []).ConfigureAwait(false);
            return;
        }

        IReadOnlyList<MyCampItem> items;
        try
        {
            items = await Task.Run(() => _store.GetItemsBoughtSince(seat.AccountId, popup)).ConfigureAwait(false);
        }
        catch (DbException ex)
        {
            _log($"[camp purchase] latest bought: database read failed: {ex.Message}");
            await send((Opcode)CampPurchaseFrames.LatestBoughtEmpty, []).ConfigureAwait(false);
            return;
        }

        if (items.Count == 0) await send((Opcode)CampPurchaseFrames.LatestBoughtEmpty, []).ConfigureAwait(false);
        else await send((Opcode)CampPurchaseFrames.LatestBought, CampPurchaseFrames.LatestBoughtList(items)).ConfigureAwait(false);
    }

    public async Task NewListAsync(uint accountId, Func<Opcode, byte[], Task> send)
    {
        ArgumentNullException.ThrowIfNull(send);
        IReadOnlyList<MyCampItem> items;
        try
        {
            items = await Task.Run(() => _store.GetItemsForAccountByWhere(accountId, MyCampItemWhere.New)).ConfigureAwait(false);
        }
        catch (DbException ex)
        {
            _log($"[camp purchase] new item list: database read failed: {ex.Message}");
            await send((Opcode)CampPurchaseFrames.NewListFailed, []).ConfigureAwait(false);
            return;
        }

        await send((Opcode)CampPurchaseFrames.NewList, CampPurchaseFrames.NewItemList(items)).ConfigureAwait(false);
    }

    private static bool ObjectMatches(PurchaseSeat seat, ReadOnlySpan<byte> payload) =>
        payload.Length >= 2 && BinaryPrimitives.ReadUInt16LittleEndian(payload) == seat.ObjectId;

    private static int RequestedCount(ReadOnlySpan<byte> payload) =>
        payload.Length >= 4 ? BinaryPrimitives.ReadUInt16LittleEndian(payload[2..]) : 0;
}
