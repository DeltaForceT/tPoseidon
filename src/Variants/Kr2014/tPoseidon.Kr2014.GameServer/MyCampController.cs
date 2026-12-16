using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.MyCamp;
using tPoseidon.Core.Game.Warp;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.Dialogs;
using tPoseidon.Core.Net.World;
using tPoseidon.Core.Net.Social;

internal sealed class MyCampController : IDisposable
{
    private readonly IMyCampStore _store;
    private readonly Func<ushort, int> _zoneType;
    private readonly IReadOnlyDictionary<ushort, ZoneGeometry> _geometry;
    private readonly Func<IReadOnlyCollection<InGameSessionState>> _sessions;
    private readonly Func<ushort, Opcode, byte[], Task> _sendToMap;
    private readonly Func<InGameSessionState, Opcode, byte[], Task> _sendToOthersOnMap;
    private readonly Func<InGameSessionState, Task> _showPlayers;
    private readonly Func<InGameSessionState, Task> _showGuest;
    private readonly Func<InGameSessionState, Task> _restoreView;
    private readonly Func<ushort> _newEntityId;
    private readonly Func<ushort, int> _seatFlags;
    private readonly Encoding _text;
    private readonly string _logTag;
    private readonly Dictionary<ulong, MyCampShell> _byOwner = new();
    private readonly Dictionary<ulong, MyCampTransfer> _transfers = new();
    private readonly SemaphoreSlim _sync = new(1, 1);
    private readonly Random _rng = new();
    private readonly HashSet<ulong> _shopLoaded = new();
    private readonly MyCampPurchaseDesk _purchase;
    private readonly MyCampNewItem _newItem;

    public MyCampController(
        IMyCampStore store, Func<ushort, int> zoneType, IReadOnlyDictionary<ushort, ZoneGeometry> geometry,
        Func<IReadOnlyCollection<InGameSessionState>> sessions, Func<ushort, Opcode, byte[], Task> sendToMap,
        Func<InGameSessionState, Opcode, byte[], Task> sendToOthersOnMap, Func<InGameSessionState, Task> showPlayers,
        Func<InGameSessionState, Task> showGuest, Func<InGameSessionState, Task> restoreView, Func<ushort> newEntityId, Func<ushort, int> seatFlags, Encoding text, string logTag)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _zoneType = zoneType ?? throw new ArgumentNullException(nameof(zoneType));
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _sendToMap = sendToMap ?? throw new ArgumentNullException(nameof(sendToMap));
        _sendToOthersOnMap = sendToOthersOnMap ?? throw new ArgumentNullException(nameof(sendToOthersOnMap));
        _showPlayers = showPlayers ?? throw new ArgumentNullException(nameof(showPlayers));
        _showGuest = showGuest ?? throw new ArgumentNullException(nameof(showGuest));
        _restoreView = restoreView ?? throw new ArgumentNullException(nameof(restoreView));
        _newEntityId = newEntityId ?? throw new ArgumentNullException(nameof(newEntityId));
        _seatFlags = seatFlags ?? throw new ArgumentNullException(nameof(seatFlags));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
        _purchase = new MyCampPurchaseDesk(_store, line => Console.WriteLine($"{_logTag} {line}"));
        _newItem = new MyCampNewItem(_store, line => Console.WriteLine($"{_logTag} {line}"));
    }

    public void Dispose() => _sync.Dispose();

    public IReadOnlyList<(ushort HouseId, ushort X, ushort Y, byte[] Spawn)> HousesOn(ushort mapId)
    {
        lock (_byOwner)
        {
            return _byOwner.Values.Where(shell => shell.FieldMap == mapId)
                .Select(shell => (shell.HouseId, shell.HouseX, shell.HouseY, MyCampFrames.House(shell, shell.OwnerId, _text)))
                .ToArray();
        }
    }

    public Func<InGameSessionState, int, Task>? SeedEvent { get; init; }

    public Task OpenAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (st.Character is not { } character) return;
        if (!MyCampFrames.TryReadOpen(payload.Span, _text, out var request))
        {
            Log(st, $"open of {payload.Length} bytes not read");
            return;
        }
        _geometry.TryGetValue(st.MapId, out var geometry);
        var refusal = MyCampRules.OpenRefusal(
            st.IsDead || st.Trade is not null || st.Mission is not null || !MyCampRules.InNormalState(st.Posture.State),
            Shell(character.CharacterId) is not null,
            _zoneType(st.MapId),
            MyCampRules.IsShellZone(st.MapId),
            geometry is null ? null : MyCampPlacement.RefusalCode(geometry, st.PlayerX, st.PlayerY),
            MyCampPlacement.FloorAt(geometry, st.PlayerX, st.PlayerY));
        var slot = refusal is null ? SlotOf(character.CharacterId) : null;
        if (refusal is null && slot is null) refusal = MyCampRules.OpenBusy;
        if (refusal is { } code)
        {
            await SendAsync(st, Opcode.S2C_MYCAMP_OPEN_REFUSED, new[] { code }).ConfigureAwait(false);
            Log(st, $"open refused: {code} (map {st.MapId} type {_zoneType(st.MapId)}, at {st.PlayerX},{st.PlayerY})");
            return;
        }
        var shell = new MyCampShell(character.CharacterId, character.OwnerAccountId, character.Name, slot!.SlotCode, slot.SlotName,
            FreeShellZone(), _newEntityId(), st.MapId, st.PlayerX, st.PlayerY, DateTime.Now)
        {
            Mode = request.WithChat ? MyCampRules.Chat : MyCampRules.Decorate,
        };
        if (request.WithChat) shell.SetChat(request.Chat.Title, request.Chat.MaxGuests, request.Chat.HasPassword, request.Chat.Password);
        shell.LoadLayout(Records(shell, guest: false));
        shell.Timers.Load(TimedItems(shell));
        lock (_byOwner) _byOwner[character.CharacterId] = shell;
        await ReleasePetAsync(st).ConfigureAwait(false);
        await _sendToOthersOnMap(st, Opcode.S2C_PLAYER_LEFT_MAP, MyCampFrames.ObjectId(st.PlayerEntityId)).ConfigureAwait(false);
        st.MyCampReturn = (st.MapId, st.PlayerX, st.PlayerY);
        st.MapId = shell.ShellZone;
        st.PlayerX = MyCampRules.OwnerX;
        st.PlayerY = MyCampRules.OwnerY;
        await _sendToMap(shell.FieldMap, MyCampFrames.HouseSpawnOpcode, MyCampFrames.House(shell, shell.OwnerId, _text)).ConfigureAwait(false);
        await StartTransferAsync(st, character.CharacterId, shell.Layout.Values.ToArray(), MyCampTransferKind.Open).ConfigureAwait(false);
        Log(st, $"opens camp (slot {shell.SlotCode}, mode {shell.Mode}, house 0x{shell.HouseId:X4} on map {shell.FieldMap}, {shell.Layout.Count} items)");
        if (SeedEvent is { } openedEvent) await openedEvent(st, tPoseidon.Core.Game.SoulSeed.SoulSeedRules.MyCampOpenEvent).ConfigureAwait(false);
    });

    public Task OwnerReadyAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (ShellOfOwner(st) is not { } shell || payload.Length < 6) return;
        if (BitConverter.ToUInt16(payload.Span[..2]) != st.PlayerEntityId) return;
        st.PlayerX = (ushort)BitConverter.ToInt16(payload.Span[2..4]);
        st.PlayerY = (ushort)BitConverter.ToInt16(payload.Span[4..6]);
        shell.SetStart(st.PlayerX, st.PlayerY);
        shell.Ready = true;
        await BroadcastHouseStateAsync(shell).ConfigureAwait(false);
        await SendAsync(st, Opcode.S2C_MYCAMP_OWNER_READY, Array.Empty<byte>()).ConfigureAwait(false);
        await _showPlayers(st).ConfigureAwait(false);
    });

    public Task TickAsync(DateTimeOffset now) => Locked(async () =>
    {
        MyCampShell[] shells;
        lock (_byOwner) shells = _byOwner.Values.Where(shell => shell.Timers.Count > 0).ToArray();
        foreach (var shell in shells)
        {
            if (Session(shell.OwnerId) is not { } owner) continue;
            foreach (var frame in MyCampFrames.TimerNotices(shell.Timers.Tick(now)))
            {
                await SendAsync(owner, Opcode.S2C_MYCAMP_ITEM_TIMER_NOTICE, frame).ConfigureAwait(false);
            }
        }
    });

    public Task TransferFirstAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character || !_transfers.TryGetValue(character.CharacterId, out var transfer)) return;
        await SendAsync(st, Opcode.S2C_MYCAMP_ITEMS, MyCampFrames.Items(transfer.NextChunk(MyCampRules.TransferChunkBytes))).ConfigureAwait(false);
    });

    public Task TransferNextAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character || !_transfers.TryGetValue(character.CharacterId, out var transfer)) return;
        if (transfer.Done)
        {
            await SendAsync(st, Opcode.S2C_MYCAMP_ITEMS_END, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        await SendAsync(st, Opcode.S2C_MYCAMP_ITEMS, MyCampFrames.Items(transfer.NextChunk(MyCampRules.TransferChunkBytes))).ConfigureAwait(false);
    });

    public Task StartShopListAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character) return;
        var slot = SlotOf(character.CharacterId);
        if (slot is null)
        {
            await SendAsync(st, Opcode.S2C_MYSHOP_ENTER_FAILED, Array.Empty<byte>()).ConfigureAwait(false);
            Log(st, "my shop camp list refused: no camp data");
            return;
        }
        var records = Records(character.OwnerAccountId, slot.SlotCode, guest: false);
        await StartTransferAsync(st, character.CharacterId, records, MyCampTransferKind.Shop).ConfigureAwait(false);
        Log(st, $"my shop camp list of {records.Count} camp items started");
    });

    public Task StartRecycleListAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character) return;
        var slot = SlotOf(character.CharacterId);
        var records = Records(character.OwnerAccountId, slot?.SlotCode, guest: false);
        await SendAsync(st, Opcode.S2C_RECYCLE_MYCAMP_TIME, RecycleFrames.MyCampListTime(DateTime.Now)).ConfigureAwait(false);
        _transfers[character.CharacterId] = new MyCampTransfer(records, MyCampTransferKind.Recycle);
        await SendAsync(st, Opcode.S2C_MYCAMP_ITEM_COUNT, MyCampFrames.ItemCount(records.Count)).ConfigureAwait(false);
        Log(st, $"recycle list of {records.Count} camp items started");
    });

    public Task DropRecycleListAsync(InGameSessionState st) => Locked(() =>
    {
        if (st.Character is { } character && _transfers.TryGetValue(character.CharacterId, out var transfer) && transfer.Kind == MyCampTransferKind.Recycle)
        {
            _transfers.Remove(character.CharacterId);
        }
        return Task.CompletedTask;
    });

    public Task TransferEndAsync(InGameSessionState st, byte result) => Locked(async () =>
    {
        if (st.Character is not { } character || !_transfers.Remove(character.CharacterId, out var transfer)) return;
        var succeeded = result == MyCampRules.TransferOk;
        switch (transfer.Kind)
        {
            case MyCampTransferKind.Recycle:
                if (succeeded) await SendAsync(st, Opcode.S2C_RECYCLE_MYCAMP_READY, RecycleFrames.MyCampListReady(character.Name, _text)).ConfigureAwait(false);
                return;
            case MyCampTransferKind.Shop:
                if (succeeded) _shopLoaded.Add(character.CharacterId);
                if (succeeded) await SendAsync(st, Opcode.S2C_MYSHOP_ENTERED, MyShopFrames.Entered(SlotOf(character.CharacterId)?.SlotName ?? string.Empty, _text)).ConfigureAwait(false);
                else await SendAsync(st, Opcode.S2C_MYSHOP_ENTER_FAILED, Array.Empty<byte>()).ConfigureAwait(false);
                return;
            case MyCampTransferKind.Open or MyCampTransferKind.ModeChange:
                if (ShellOfOwner(st) is not { } own) return;
                if (!succeeded) await CloseAsync(own, MyCampRules.CloseReasonNone).ConfigureAwait(false);
                else if (transfer.Kind == MyCampTransferKind.Open) await SendAsync(st, Opcode.S2C_MYCAMP_OWNER_ENTER, MyCampFrames.OwnerEnter(own, _text)).ConfigureAwait(false);
                else await SendAsync(st, Opcode.S2C_MYCAMP_MODE, new[] { own.Mode }).ConfigureAwait(false);
                return;
        }
        if (ReturningOwnerShell(st) is { } returning)
        {
            if (!succeeded)
            {
                returning.OwnerAway = true;
                returning.OwnerReturned = false;
                await AbandonOwnerEntryAsync(st, returning).ConfigureAwait(false);
                await SendAsync(st, Opcode.S2C_MYCAMP_ENTER_REFUSED, new[] { MyCampRules.EnterFailed }).ConfigureAwait(false);
                return;
            }
            await SendAsync(st, Opcode.S2C_MYCAMP_GUEST_ENTER, MyCampFrames.GuestEnter(returning, st.PlayerX, st.PlayerY, _text, MyCampFrames.OwnerView)).ConfigureAwait(false);
            return;
        }
        if (GuestShell(character.CharacterId) is not { } shell) return;
        if (!succeeded)
        {
            shell.RemoveGuest(character.CharacterId);
            await RestorePetAsync(st, announce: true).ConfigureAwait(false);
            await SendAsync(st, Opcode.S2C_MYCAMP_ENTER_REFUSED, new[] { MyCampRules.EnterFailed }).ConfigureAwait(false);
            return;
        }
        await _sendToOthersOnMap(st, Opcode.S2C_PLAYER_LEFT_MAP, MyCampFrames.ObjectId(st.PlayerEntityId)).ConfigureAwait(false);
        st.MyCampReturn = (st.MapId, st.PlayerX, st.PlayerY);
        st.MapId = shell.ShellZone;
        st.PlayerX = shell.StartX;
        st.PlayerY = shell.StartY;
        await SendAsync(st, Opcode.S2C_MYCAMP_GUEST_ENTER, MyCampFrames.GuestEnter(shell, st.PlayerX, st.PlayerY, _text)).ConfigureAwait(false);
        Log(st, $"enters the camp of {shell.OwnerName} ({shell.Guests.Count} guests)");
    });

    private async Task AbandonOwnerEntryAsync(InGameSessionState st, MyCampShell shell)
    {
        if (st.MyCampReturn is { } origin)
        {
            st.MapId = origin.Map;
            st.PlayerX = origin.X;
            st.PlayerY = origin.Y;
        }
        else
        {
            st.MapId = shell.FieldMap;
            st.PlayerX = shell.HouseX;
            st.PlayerY = shell.HouseY;
        }
        st.MyCampReturn = null;
        await _restoreView(st).ConfigureAwait(false);
        await RestorePetAsync(st, announce: true).ConfigureAwait(false);
    }

    public Task GuestRefreshAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) =>
        payload.Length < sizeof(ushort) || System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(payload.Span) != st.PlayerEntityId
            ? Task.CompletedTask
            : GuestLoadedAsync(st);

    public Task GuestLoadedAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character || (GuestShell(character.CharacterId) ?? ReturningOwnerShell(st)) is not { } shell || st.MapId != shell.ShellZone || shell.Mode == MyCampRules.Decorate) return;
        await _showGuest(st).ConfigureAwait(false);
        await _sendToMap(shell.FieldMap, Opcode.S2C_MYCAMP_GUEST_COUNT, MyCampFrames.GuestCount(shell)).ConfigureAwait(false);
        await SendAsync(st, Opcode.S2C_MYCAMP_GUEST_LOADED, Array.Empty<byte>()).ConfigureAwait(false);
    });

    public Task EnterAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (st.Character is not { } character || !MyCampFrames.TryReadEnter(payload.Span, _text, out var request)) return;
        MyCampShell? shell;
        lock (_byOwner) shell = _byOwner.Values.FirstOrDefault(candidate => candidate.HouseId == request.HouseId && candidate.FieldMap == st.MapId);
        _geometry.TryGetValue(st.MapId, out var geometry);
        byte? refusal;
        if (MyCampRules.IsShellZone(st.MapId) || shell is null) refusal = MyCampRules.EnterFailed;
        else if (MyCampRules.BlockedTile(MyCampPlacement.FloorAt(geometry, st.PlayerX, st.PlayerY))) refusal = MyCampRules.EnterOxQuizFloor;
        else if (GuestShell(character.CharacterId) is not null || !MyCampRules.InNormalState(st.Posture.State)) refusal = MyCampRules.EnterFailed;
        else refusal = shell.EnterRefusal(character.CharacterId, request.Password, st.GameMasterAttribute, DateTimeOffset.UtcNow);
        if (refusal is { } code)
        {
            await SendAsync(st, Opcode.S2C_MYCAMP_ENTER_REFUSED, new[] { code }).ConfigureAwait(false);
            Log(st, $"enter of house 0x{request.HouseId:X4} refused: {code}");
            return;
        }
        await ReleasePetAsync(st).ConfigureAwait(false);
        if (character.CharacterId == shell!.OwnerId)
        {
            shell.OwnerAway = false;
            shell.OwnerReturned = true;
            await _sendToOthersOnMap(st, Opcode.S2C_PLAYER_LEFT_MAP, MyCampFrames.ObjectId(st.PlayerEntityId)).ConfigureAwait(false);
            st.MyCampReturn = (st.MapId, st.PlayerX, st.PlayerY);
            st.MapId = shell.ShellZone;
            st.PlayerX = shell.StartX;
            st.PlayerY = shell.StartY;
            await StartTransferAsync(st, character.CharacterId, shell.Placed(), MyCampTransferKind.Guest).ConfigureAwait(false);
            Log(st, $"returns to his camp as its owner ({shell.Guests.Count} guests, {shell.Layout.Count} items)");
            return;
        }
        shell.AddGuest(character.CharacterId);
        await StartTransferAsync(st, character.CharacterId, shell.Placed(), MyCampTransferKind.Guest).ConfigureAwait(false);
    });

    public Task LeaveAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character || !MyCampRules.IsShellZone(st.MapId))
        {
            await SendAsync(st, Opcode.S2C_MYCAMP_LEAVE_REFUSED, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        if (GuestShell(character.CharacterId) is { } shell)
        {
            await GuestOutAsync(st, shell, null).ConfigureAwait(false);
            return;
        }
        if (Shell(character.CharacterId) is { } own)
        {
            Save(own);
            own.OwnerAway = true;
            _transfers.Remove(character.CharacterId);
            await ReturnAsync(st, own, null, announceGuestCount: true).ConfigureAwait(false);
            Log(st, $"leaves the camp standing ({own.Guests.Count} guests, {own.Placed().Count} placed items saved)");
        }
    });

    public Task CloseRequestAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character || Shell(character.CharacterId) is not { } shell)
        {
            await SendAsync(st, Opcode.S2C_MYCAMP_CLOSE_REFUSED, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        await CloseAsync(shell, MyCampRules.CloseReasonOwnerRequest).ConfigureAwait(false);
    });

    public bool OwnsCamp(ulong ownerId) => Shell(ownerId) is not null;

    public async Task<byte> RemoveByGameMasterAsync(ulong ownerId)
    {
        await _sync.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Shell(ownerId) is not { } shell) return GameMasterFrames.MyCampMissing;
            if (!shell.Ready) return GameMasterFrames.MyCampBusy;
            await CloseAsync(shell, MyCampRules.CloseReasonGameMaster).ConfigureAwait(false);
            return GameMasterFrames.MyCampRemoved;
        }
        finally
        {
            _sync.Release();
        }
    }

    public Task MoveNewItemAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        var outcome = _newItem.Move(PurchaseSeatOf(st), payload.Span);
        switch (outcome.Result)
        {
            case NewItemResult.Refused:
                await SendAsync(st, Opcode.S2C_MYCAMP_NEW_ITEM_REFUSED, Array.Empty<byte>()).ConfigureAwait(false);
                return;
            case NewItemResult.Moved:
                if (ShellOfOwner(st) is { } shell && !st.InMyShop)
                {
                    shell.Apply(new[] { new MyCampItemRecord(outcome.ItemUid, 0, outcome.ItemIndex, outcome.LimitDate, MyCampRules.StateInventory) });
                }
                await SendAsync(st, Opcode.S2C_MYCAMP_NEW_ITEM_MOVED, MyCampFrames.NewItemMoved(outcome.ItemUid, outcome.ItemIndex, outcome.LimitDate)).ConfigureAwait(false);
                return;
        }
    });

    public Task PreparePurchaseAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(() =>
        _purchase.PrepareAsync(PurchaseSeatOf(st), payload, (opcode, frame) => SendAsync(st, opcode, frame)));

    public Task LatestBoughtAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(() =>
        _purchase.LatestBoughtAsync(PurchaseSeatOf(st), payload, (opcode, frame) => SendAsync(st, opcode, frame)));

    public Task NewListAsync(InGameSessionState st) => Locked(() =>
        st.Character is { } character
            ? _purchase.NewListAsync(character.OwnerAccountId, (opcode, frame) => SendAsync(st, opcode, frame))
            : Task.CompletedTask);

    public Task SmallCatalogAsync(InGameSessionState st, ReadOnlyMemory<byte> payload)
    {
        var (opcode, frame) = CampCatalogFrames.AnswerSmallList(payload.Span);
        return SendAsync(st, opcode, frame);
    }

    public Task ShopClosedAsync(InGameSessionState st) => Locked(() =>
    {
        if (st.Character is { } character)
        {
            _shopLoaded.Remove(character.CharacterId);
            _purchase.Forget(character.CharacterId);
        }
        return Task.CompletedTask;
    });

    private PurchaseSeat PurchaseSeatOf(InGameSessionState st)
    {
        if (st.Character is not { } character) return default;
        if (st.InMyShop) return new PurchaseSeat(PurchaseShell.PurchaseShop, character.CharacterId, character.OwnerAccountId, st.PlayerEntityId, _shopLoaded.Contains(character.CharacterId));
        return ShellOfOwner(st) is not null
            ? new PurchaseSeat(PurchaseShell.CampShell, character.CharacterId, character.OwnerAccountId, st.PlayerEntityId, true)
            : default;
    }

    public Task ModeAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (st.Character is not { } character || ShellOfOwner(st) is not { } shell || !MyCampFrames.TryReadMode(payload.Span, _text, out var request)) return;
        if (request.ObjectId != st.PlayerEntityId || request.Mode > MyCampRules.Shop || request.Mode == shell.Mode) return;
        shell.Mode = request.Mode;
        if (request.Chat is { } chat)
        {
            shell.SetChat(chat.Title, chat.MaxGuests, chat.HasPassword, chat.Password, clampMaxGuests: false);
            Save(shell);
            await SendAsync(st, Opcode.S2C_MYCAMP_MODE, new[] { shell.Mode }).ConfigureAwait(false);
            await BroadcastHouseStateAsync(shell).ConfigureAwait(false);
        }
        else
        {
            if (request.Mode == MyCampRules.Decorate)
            {
                foreach (var guest in shell.Guests.ToArray())
                {
                    if (Session(guest) is { } guestSt) await GuestOutAsync(guestSt, shell, MyCampRules.KickReasonModeChange).ConfigureAwait(false);
                }
            }
            shell.LoadLayout(Records(shell, guest: false));
            await BroadcastHouseStateAsync(shell).ConfigureAwait(false);
            await StartTransferAsync(st, character.CharacterId, shell.Layout.Values.ToArray(), MyCampTransferKind.ModeChange).ConfigureAwait(false);
        }
        Log(st, $"camp mode {shell.Mode}");
    });

    private async Task BroadcastHouseStateAsync(MyCampShell shell)
    {
        var flags = shell.SetHouseMode(shell.Mode);
        if (flags == 0) return;
        await _sendToMap(shell.FieldMap, Opcode.S2C_MYCAMP_HOUSE_UPDATE, MyCampFrames.HouseUpdate(shell, flags, _text)).ConfigureAwait(false);
    }

    public Task ChatInfoAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (ShellOfOwner(st) is not { } shell || !MyCampFrames.TryReadChatInfo(payload.Span, _text, out var chatObjectId, out var chat) || chatObjectId != st.PlayerEntityId) return;
        shell.SetChat(chat.Title, chat.MaxGuests, chat.HasPassword, chat.Password);
        await _sendToMap(shell.FieldMap, Opcode.S2C_MYCAMP_HOUSE_UPDATE, MyCampFrames.HouseUpdate(shell, MyCampRules.HouseFlagChat, _text)).ConfigureAwait(false);
        await _sendToMap(shell.ShellZone, Opcode.S2C_MYCAMP_CHAT_INFO, MyCampFrames.ChatInfo(shell, _text)).ConfigureAwait(false);
    });

    public Task RenameAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(() =>
    {
        if (ShellOfOwner(st) is not { } shell || payload.Length < 2 || BitConverter.ToUInt16(payload.Span[..2]) != st.PlayerEntityId) return Task.CompletedTask;
        if (!MyCampFrames.TryReadText(payload.Span, 2, _text, out var name))
        {
            Log(st, "slot name not read");
            return Task.CompletedTask;
        }
        shell.SlotName = MyCampRules.FitText(name, _text);
        _store.UpdateSlotName(shell.SlotCode, shell.SlotName);
        return Task.CompletedTask;
    });

    public Task ModelAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (ShellOfOwner(st) is not { } shell || payload.Length < 2) return;
        shell.Model = BitConverter.ToUInt16(payload.Span[..2]);
        await _sendToMap(shell.FieldMap, Opcode.S2C_MYCAMP_HOUSE_UPDATE, MyCampFrames.HouseUpdate(shell, MyCampRules.HouseFlagModel, _text)).ConfigureAwait(false);
    });

    public Task SaveObjectsAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(() =>
    {
        if (ShellOfOwner(st) is not { } shell) return Task.CompletedTask;
        if (!MyCampFrames.TryReadItems(payload.Span, out var records))
        {
            Log(st, $"object save of {payload.Length} bytes not read");
            return Task.CompletedTask;
        }
        shell.Apply(records.Where(record => shell.Layout.ContainsKey(record.ItemUid)));
        return Task.CompletedTask;
    });

    public Task ShoutAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (ShellOfOwner(st) is not { } shell || !MyCampFrames.TryReadText(payload.Span, 0, _text, out var text) || text.Length == 0) return;
        await _sendToMap(shell.ShellZone, Opcode.S2C_MYCAMP_SHOUT, MyCampFrames.Text(text, _text)).ConfigureAwait(false);
    });

    public Task KickAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (ShellOfOwner(st) is not { } shell || payload.Length < 2) return;
        var target = BitConverter.ToUInt16(payload.Span[..2]);
        var guest = _sessions().FirstOrDefault(session => session.PlayerEntityId == target && session.Character is { } c && shell.Guests.Contains(c.CharacterId));
        if (target == st.PlayerEntityId || guest?.Character is not { } guestCharacter)
        {
            await SendAsync(st, Opcode.S2C_MYCAMP_KICK_REFUSED, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        await SendAsync(st, Opcode.S2C_MYCAMP_KICKED_OK, Array.Empty<byte>()).ConfigureAwait(false);
        await _sendToMap(shell.ShellZone, Opcode.S2C_MYCAMP_GUEST_KICKED, MyCampFrames.ObjectId(target)).ConfigureAwait(false);
        shell.Ban(guestCharacter.CharacterId, DateTimeOffset.UtcNow);
        await GuestOutAsync(guest, shell, null).ConfigureAwait(false);
        Log(st, $"kicks {guestCharacter.Name} out of the camp");
    });

    public Task SitAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (!MyCampFrames.TryReadSit(payload.Span, out var objectUid, out var state)) return;
        if (state != MyCampSeating.Sitting && state != MyCampSeating.Standing) return;
        if (SeatingShell(st) is not { } shell) return;
        var refused = true;
        if (shell.Layout.TryGetValue(objectUid, out var record) && record.State == MyCampRules.StatePlaced)
        {
            if (state == MyCampSeating.Sitting)
                refused = shell.Seating.Sit(objectUid, MyCampSeating.SeatCount(_seatFlags(record.ItemIndex)), st.PlayerEntityId, state) < 0;
            else
                refused = !shell.Seating.Stand(objectUid, st.PlayerEntityId);
        }
        if (refused)
        {
            await SendAsync(st, Opcode.S2C_MYCAMP_SIT_REFUSED, MyCampFrames.SitAnswer(objectUid, state)).ConfigureAwait(false);
            return;
        }
        if (state == MyCampSeating.Sitting) st.Posture.SeatInCamp();
        else st.Posture.StandUp();
        await _sendToMap(shell.ShellZone, Opcode.S2C_MYCAMP_SIT, MyCampFrames.Sit(st.PlayerEntityId, objectUid, state)).ConfigureAwait(false);
        await SendAsync(st, Opcode.S2C_MYCAMP_SIT_OK, MyCampFrames.SitAnswer(objectUid, state)).ConfigureAwait(false);
        Log(st, state == MyCampSeating.Sitting ? $"sits on camp object {objectUid}" : $"stands up from camp object {objectUid}");
    });

    public Task LeftAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character) return;
        _transfers.Remove(character.CharacterId);
        _shopLoaded.Remove(character.CharacterId);
        _purchase.Forget(character.CharacterId);
        await RestorePetAsync(st, announce: false).ConfigureAwait(false);
        if (Shell(character.CharacterId) is { } own)
        {
            await CloseAsync(own, MyCampRules.CloseReasonOwnerLogout).ConfigureAwait(false);
            return;
        }
        if (GuestShell(character.CharacterId) is { } shell)
        {
            shell.RemoveGuest(character.CharacterId);
            shell.Seating.Release(st.PlayerEntityId);
            await _sendToMap(shell.FieldMap, Opcode.S2C_MYCAMP_GUEST_COUNT, MyCampFrames.GuestCount(shell)).ConfigureAwait(false);
        }
    });

    private async Task StartTransferAsync(InGameSessionState st, ulong characterId, IReadOnlyCollection<MyCampItemRecord> records, MyCampTransferKind kind)
    {
        _transfers[characterId] = new MyCampTransfer(records, kind);
        if (kind != MyCampTransferKind.Guest) await SendAsync(st, Opcode.S2C_TIMER_ITEM_CLOCK, TimedItemFrames.Clock(DateTime.UtcNow)).ConfigureAwait(false);
        await SendAsync(st, Opcode.S2C_MYCAMP_ITEM_COUNT, MyCampFrames.ItemCount(records.Count)).ConfigureAwait(false);
    }

    private async Task CloseAsync(MyCampShell shell, byte reason)
    {
        if (reason == MyCampRules.CloseReasonOwnerRequest) Save(shell);
        lock (_byOwner) _byOwner.Remove(shell.OwnerId);
        await _sendToMap(shell.FieldMap, Opcode.S2C_ENTITY_DESPAWN, MyCampFrames.ObjectId(shell.HouseId)).ConfigureAwait(false);
        foreach (var guest in shell.Guests.ToArray())
        {
            if (Session(guest) is { } guestSt) await GuestOutAsync(guestSt, shell, reason).ConfigureAwait(false);
        }
        if (Session(shell.OwnerId) is { } owner)
        {
            _transfers.Remove(shell.OwnerId);
            if (owner.MapId == shell.ShellZone) await ReturnAsync(owner, shell, null).ConfigureAwait(false);
            await SendAsync(owner, Opcode.S2C_MYCAMP_CLOSED, Array.Empty<byte>()).ConfigureAwait(false);
        }
        Console.WriteLine($"{_logTag} [mycamp] camp of {shell.OwnerName} closed, reason {reason} ({shell.Placed().Count} placed items)");
    }

    private async Task GuestOutAsync(InGameSessionState guest, MyCampShell shell, byte? kickReason)
    {
        if (guest.Character is not { } character) return;
        shell.RemoveGuest(character.CharacterId);
        shell.Seating.Release(guest.PlayerEntityId);
        _transfers.Remove(character.CharacterId);
        if (guest.MapId == shell.ShellZone)
        {
            await ReturnAsync(guest, shell, kickReason, announceGuestCount: true).ConfigureAwait(false);
            return;
        }
        await _sendToMap(shell.FieldMap, Opcode.S2C_MYCAMP_GUEST_COUNT, MyCampFrames.GuestCount(shell)).ConfigureAwait(false);
    }

    private async Task ReturnAsync(InGameSessionState st, MyCampShell shell, byte? kickReason, bool announceGuestCount = false)
    {
        await _sendToOthersOnMap(st, Opcode.S2C_PLAYER_LEFT_MAP, MyCampFrames.ObjectId(st.PlayerEntityId)).ConfigureAwait(false);
        var zone = st.MyCampReturn?.Map ?? shell.FieldMap;
        st.MyCampReturn = null;
        if (kickReason is { } reason) await SendAsync(st, Opcode.S2C_MYCAMP_KICK_OUT, MyCampFrames.Kicked(zone, shell.HouseX, shell.HouseY, reason)).ConfigureAwait(false);
        else await SendAsync(st, Opcode.S2C_MYCAMP_RETURN, MyCampFrames.Return(zone, shell.HouseX, shell.HouseY)).ConfigureAwait(false);
        if (announceGuestCount) await _sendToMap(shell.FieldMap, Opcode.S2C_MYCAMP_GUEST_COUNT, MyCampFrames.GuestCount(shell)).ConfigureAwait(false);
        await SendAsync(st, Opcode.S2C_MYCAMP_LEFT, Array.Empty<byte>()).ConfigureAwait(false);
        st.MapId = zone;
        st.PlayerX = shell.HouseX;
        st.PlayerY = shell.HouseY;
        st.Posture.StandUp();
        await _restoreView(st).ConfigureAwait(false);
        await RestorePetAsync(st, announce: true).ConfigureAwait(false);
    }

    private static Task ReleasePetAsync(InGameSessionState st) =>
        st.ReleasePetTemporarily is { } release ? release() : Task.CompletedTask;

    private static Task RestorePetAsync(InGameSessionState st, bool announce) =>
        st.RestorePet is { } restore ? restore(announce) : Task.CompletedTask;

    private void Save(MyCampShell shell)
    {
        var placed = shell.Placed().Select(record => new MyCampDeco
        {
            SlotCode = shell.SlotCode,
            ItemUid = record.ItemUid,
            DecoX = record.X,
            DecoY = record.Y,
            DecoZ = record.Z,
            DecoDirection = record.Direction,
            ParentsUid = record.ParentsUid,
        }).ToArray();
        _store.ReplaceDeco(shell.SlotCode, placed);
    }

    private List<(ulong ItemUid, ushort ItemIndex, DateTimeOffset Limit)> TimedItems(MyCampShell shell)
    {
        var items = _store.GetItemsForAccount(shell.AccountId).ToDictionary(item => item.ItemUid);
        var timed = new List<(ulong, ushort, DateTimeOffset)>();
        foreach (var record in shell.Layout.Values.Where(record => record.State != MyCampRules.StateInventory))
        {
            if (items.TryGetValue(record.ItemUid, out var item) && MyCampTimerRules.LimitOf(item.ItemFlag, item.ItemUseDate, item.ItemUseTime) is { } limit)
            {
                timed.Add((record.ItemUid, record.ItemIndex, limit));
            }
        }
        return timed;
    }

    private List<MyCampItemRecord> Records(MyCampShell shell, bool guest) => Records(shell.AccountId, shell.SlotCode, guest);

    private List<MyCampItemRecord> Records(uint accountId, ulong? slotCode, bool guest)
    {
        var items = _store.GetItemsForAccount(accountId).ToDictionary(item => item.ItemUid);
        var deco = slotCode is { } code ? _store.GetDecoForSlot(code) : Array.Empty<MyCampDeco>();
        var placedUids = _store.GetPlacedItemUidsForAccount(accountId);
        var records = new List<MyCampItemRecord>();
        foreach (var row in deco)
        {
            if (!items.TryGetValue(row.ItemUid, out var item) || item.ItemWhere == MyCampItemWhere.Deleted) continue;
            records.Add(new MyCampItemRecord(row.ItemUid, row.ParentsUid, (ushort)item.ItemIndex, 0, MyCampRules.StatePlaced, row.DecoX, row.DecoY, row.DecoZ, row.DecoDirection));
        }
        if (guest) return records;
        var inventory = items.Values.Where(item => item.ItemWhere == MyCampItemWhere.Inventory && !placedUids.Contains(item.ItemUid))
            .OrderBy(item => item.ItemUid).Take(MyCampRules.InventoryCap).ToArray();
        records.AddRange(inventory.Select(item => new MyCampItemRecord(item.ItemUid, 0, (ushort)item.ItemIndex, 0, MyCampRules.StateInventory)));
        records.AddRange(items.Values.Where(item => item.ItemWhere == MyCampItemWhere.New && !placedUids.Contains(item.ItemUid))
            .OrderBy(item => item.ItemUid).Take(MyCampRules.ItemCap - inventory.Length)
            .Select(item => new MyCampItemRecord(item.ItemUid, 0, (ushort)item.ItemIndex, 0, MyCampRules.StateNew)));
        return records;
    }

    private MyCampSlot? SlotOf(ulong characterId) =>
        _store.GetSlotsForCharacter(characterId).OrderByDescending(slot => slot.SlotUpToDate).FirstOrDefault();

    private ushort FreeShellZone()
    {
        lock (_byOwner)
        {
            var used = _byOwner.Values.Select(shell => shell.ShellZone).ToHashSet();
            var zone = MyCampRules.ShellZoneBase;
            while (used.Contains(zone)) zone++;
            return zone;
        }
    }

    private MyCampShell? Shell(ulong ownerId)
    {
        lock (_byOwner) return _byOwner.GetValueOrDefault(ownerId);
    }

    public bool IsWarehouseRequestOfOwner(InGameSessionState st, ReadOnlyMemory<byte> payload) =>
        ShellOfOwner(st) is not null
        && MyCampFrames.TryReadWarehouseRequest(payload.Span, out var entityId)
        && entityId == st.PlayerEntityId;

    private MyCampShell? ShellOfOwner(InGameSessionState st) =>
        st.Character is { } character && Shell(character.CharacterId) is { } shell && st.MapId == shell.ShellZone && !shell.OwnerAway && !shell.Guests.Contains(character.CharacterId) ? shell : null;

    private MyCampShell? SeatingShell(InGameSessionState st)
    {
        if (st.Character is not { } character || !MyCampRules.IsShellZone(st.MapId)) return null;
        var shell = Shell(character.CharacterId) ?? GuestShell(character.CharacterId);
        return shell is not null && shell.ShellZone == st.MapId ? shell : null;
    }

    private MyCampShell? ReturningOwnerShell(InGameSessionState st) =>
        st.Character is { } character && Shell(character.CharacterId) is { OwnerAway: false, OwnerReturned: true } shell && st.MapId == shell.ShellZone
            ? shell
            : null;

    private MyCampShell? GuestShell(ulong guestId)
    {
        lock (_byOwner) return _byOwner.Values.FirstOrDefault(shell => shell.Guests.Contains(guestId));
    }

    private InGameSessionState? Session(ulong characterId) =>
        _sessions().FirstOrDefault(session => session.Character?.CharacterId == characterId);

    private async Task Locked(Func<Task> action)
    {
        await _sync.WaitAsync().ConfigureAwait(false);
        try
        {
            await action().ConfigureAwait(false);
        }
        finally
        {
            _sync.Release();
        }
    }

    private void Log(InGameSessionState st, string what) =>
        Console.WriteLine($"{_logTag} [mycamp] 0x{st.PlayerEntityId:X4} {what}");

    private Task SendAsync(InGameSessionState player, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_rng) randKey = (byte)_rng.Next(1, 256);
        return player.SendFrameAsync(opcode, payload, randKey, default);
    }
}
