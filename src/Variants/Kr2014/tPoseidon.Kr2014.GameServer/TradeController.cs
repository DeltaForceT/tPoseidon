using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;
using tPoseidon.Core.Game.Trade;
using tPoseidon.Core.Net.World;

internal sealed class TradeSide
{
    public TradeSide(InGameSessionState player)
    {
        Player = player;
    }

    public InGameSessionState Player { get; }
    public bool Ready { get; set; }
    public uint Money { get; set; }
    public TradeOfferSlot[] Slots { get; } = new TradeOfferSlot[TradeFrames.SlotsPerSide];

    public IEnumerable<TradeOfferSlot> Offered => Slots.Where(slot => !slot.IsEmpty);
}

internal sealed class TradeSession
{
    public TradeSession(InGameSessionState inviter, InGameSessionState invitee)
    {
        Inviter = new TradeSide(inviter);
        Invitee = new TradeSide(invitee);
    }

    public object Gate { get; } = new();
    public TradeSide Inviter { get; }
    public TradeSide Invitee { get; }
    public bool Joined { get; set; }
    public TradeExchange Exchange { get; } = new();
    public bool Committing { get; set; }

    public TradeSide SideOf(InGameSessionState player) => ReferenceEquals(Inviter.Player, player) ? Inviter : Invitee;

    public TradeParty PartyOf(InGameSessionState player) => ReferenceEquals(Inviter.Player, player) ? TradeParty.Inviter : TradeParty.Invitee;

    public TradeSide OppositeOf(InGameSessionState player) => ReferenceEquals(Inviter.Player, player) ? Invitee : Inviter;
}

internal sealed class TradeController
{
    public static readonly IReadOnlySet<ushort> RefusingZones = new HashSet<ushort> { 0x2F, 0xDA };
    public const int NotExchangeableOption = 0x400;
    public const int PropertyOptionsClass = 2;

    public Func<Item, IReadOnlyList<ItemProperty>>? FullProperties { get; init; }

    private readonly MasterTrade _master;
    private readonly IItemStore _items;
    private readonly tPoseidon.Core.LibConfig.IItemParamLookup _catalog;
    private readonly IItemPropertyStore _properties;
    private readonly Encoding _text;
    private readonly Func<ushort, ushort, InGameSessionState?> _playerOnMap;
    private readonly int _bagCapacity;
    private readonly string _logTag;
    private readonly Random _rng = new();
    private readonly object _rngGate = new();

    public TradeController(
        MasterTrade master, IItemStore items, tPoseidon.Core.LibConfig.IItemParamLookup catalog, IItemPropertyStore properties,
        Encoding text, Func<ushort, ushort, InGameSessionState?> playerOnMap, int bagCapacity, string logTag)
    {
        _master = master ?? throw new ArgumentNullException(nameof(master));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _properties = properties ?? throw new ArgumentNullException(nameof(properties));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _playerOnMap = playerOnMap ?? throw new ArgumentNullException(nameof(playerOnMap));
        _bagCapacity = bagCapacity;
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
    }

    public async Task InviteAsync(InGameSessionState self, ReadOnlyMemory<byte> body)
    {
        if (self.Character is not { } character || !TradeFrames.TryReadInvite(body.Span, out var targetId)) return;
        var target = _playerOnMap(self.MapId, targetId);
        if (target is null || ReferenceEquals(target, self) || TradeInviteRules.InviterRefused(self.IsDead) || !TradeInviteRules.TargetFree(ParticipantOf(target)))
        {
            await SendAsync(self, Opcode.TRADE_UNAVAILABLE).ConfigureAwait(false);
            return;
        }
        if (self.Trade is not null)
        {
            Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} invites while trading: old trade cancelled");
            await CloseAsync(self).ConfigureAwait(false);
            return;
        }
        if (RefusingZones.Contains(self.MapId))
        {
            await SendAsync(self, Opcode.TRADE_UNAVAILABLE).ConfigureAwait(false);
            return;
        }
        var session = new TradeSession(self, target);
        self.Trade = session;
        target.Trade = session;
        Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} invites 0x{target.PlayerEntityId:X4}");
        await SendAsync(target, Opcode.TRADE_INVITE, TradeFrames.Invite(self.PlayerEntityId, character.Name, _text)).ConfigureAwait(false);
    }

    private static TradeParticipant ParticipantOf(InGameSessionState player) => new(
        player.Posture.State,
        player.IsDead,
        player.Trade is not null,
        player.InCardBattle,
        player.Stall is not null,
        player.VisitingKeeper is not null,
        player.InDialog,
        player.Dig is not null,
        player.CardIdentify || player.WorldMapOpen || player.CoupleMaking is not null || player.CoupleSelecting || player.MarriageExchange);

    public async Task AcceptAsync(InGameSessionState self)
    {
        if (self.Trade is not { } session || !ReferenceEquals(session.Invitee.Player, self) || session.Joined)
        {
            await SendAsync(self, Opcode.TRADE_CLOSED).ConfigureAwait(false);
            return;
        }
        lock (session.Gate) session.Joined = true;
        Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} joins 0x{session.Inviter.Player.PlayerEntityId:X4}");
        await SendAsync(session.Inviter.Player, Opcode.TRADE_JOINED).ConfigureAwait(false);
        await SendAsync(self, Opcode.TRADE_OPENED).ConfigureAwait(false);
    }

    public Task DeclineAsync(InGameSessionState self) => CloseAsync(self);

    public Task CancelAsync(InGameSessionState self) => CloseAsync(self);

    public async Task CloseAsync(InGameSessionState self)
    {
        if (self.Trade is not { } session)
        {
            await SendAsync(self, Opcode.TRADE_CLOSED).ConfigureAwait(false);
            return;
        }
        var opposite = session.OppositeOf(self).Player;
        lock (session.Gate)
        {
            if (session.Committing) return;
            Detach(session);
        }
        Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} closes the trade with 0x{opposite.PlayerEntityId:X4}");
        await SendAsync(self, Opcode.TRADE_CLOSED).ConfigureAwait(false);
        await SendAsync(opposite, Opcode.TRADE_CLOSED).ConfigureAwait(false);
    }

    public async Task InterruptAsync(InGameSessionState self)
    {
        if (self.Trade is null) return;
        Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} acts: trade interrupted");
        await CloseAsync(self).ConfigureAwait(false);
    }

    public async Task LeaveAsync(InGameSessionState self)
    {
        if (self.Trade is not { } session) return;
        var opposite = session.OppositeOf(self).Player;
        lock (session.Gate)
        {
            if (session.Committing) return;
            Detach(session);
        }
        await SendAsync(opposite, Opcode.TRADE_CLOSED).ConfigureAwait(false);
    }

    public async Task UpdateAsync(InGameSessionState self, ReadOnlyMemory<byte> body)
    {
        if (self.Trade is not { Joined: true } session || self.Character is not { } character || self.Stats is not { } stats) return;
        if (!TradeFrames.TryReadUpdate(body.Span, out var ready, out var money, out var slots))
        {
            await CloseAsync(self).ConfigureAwait(false);
            return;
        }
        var own = session.SideOf(self);
        var opposite = session.OppositeOf(self);
        var bag = _items.GetForCharacterBySlotKind(character.CharacterId, SlotKind.Inventory);
        ushort code;
        lock (session.Gate)
        {
            if (session.Committing) return;
            code = session.Exchange.IsChecked(session.PartyOf(self)) ? TradeFrames.CodeAlreadyChecked
                : !slots.Where(slot => !slot.IsEmpty).All(slot => Holds(bag, slot)) ? TradeFrames.CodeBagMismatch
                : slots.Where(slot => !slot.IsEmpty).Select(slot => slot.WireUid).Distinct().Count() != slots.Count(slot => !slot.IsEmpty) ? TradeFrames.CodeBagMismatch
                : !slots.Where(slot => !slot.IsEmpty).All(slot => Exchangeable(bag, slot)) ? TradeFrames.CodeNotExchangeable
                : money > stats.Money || money > TradeRules.MaxOfferedMoney ? TradeFrames.CodeMoneyInvalid
                : (long)(opposite.Player.Stats?.Money ?? 0) + money >= TradeRules.OppositeMoneyCap ? TradeFrames.CodeOppositeMoneyOver
                : TradeFrames.CodeOk;
            if (code == TradeFrames.CodeOk)
            {
                own.Ready = ready;
                own.Money = money;
                for (var index = 0; index < TradeFrames.SlotsPerSide; index++) own.Slots[index] = index < slots.Count ? slots[index] : default;
            }
        }
        if (code is not (TradeFrames.CodeOk or TradeFrames.CodeMoneyInvalid or TradeFrames.CodeOppositeMoneyOver))
        {
            Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} update refused with code {code}");
            await CloseAsync(self).ConfigureAwait(false);
            return;
        }
        await SendUpdateAsync(session, own, code).ConfigureAwait(false);
    }

    public async Task CheckAsync(InGameSessionState self, ReadOnlyMemory<byte> body)
    {
        if (self.Trade is not { Joined: true } session || !TradeFrames.TryReadFlag(body.Span, out var isChecked)) return;
        var party = session.PartyOf(self);
        TradeCheckView actorView;
        TradeCheckView partnerView;
        lock (session.Gate)
        {
            if (session.Committing) return;
            session.Exchange.SetChecked(party, isChecked);
            actorView = session.Exchange.CheckViewFor(party);
            partnerView = session.Exchange.CheckViewFor(TradeExchange.Opposite(party));
        }
        foreach (var (recipient, view) in new[] { (self, actorView), (session.OppositeOf(self).Player, partnerView) })
        {
            await SendAsync(recipient, Opcode.TRADE_PARTNER_CHECK, TradeFrames.CheckState(view.OwnChecked, view.OwnIsFirstChecker)).ConfigureAwait(false);
            await SendAsync(recipient, Opcode.TRADE_CHECK, TradeFrames.CheckState(view.PartnerChecked, view.OwnIsFirstChecker)).ConfigureAwait(false);
        }
    }

    public async Task ConfirmAsync(InGameSessionState self)
    {
        if (self.Trade is not { Joined: true } session) return;
        bool mayProceed;
        lock (session.Gate) mayProceed = !session.Committing && session.Exchange.MayProceedToConfirm(session.PartyOf(self));
        if (!mayProceed)
        {
            await CloseAsync(self).ConfigureAwait(false);
            return;
        }
        await SendAsync(self, Opcode.TRADE_CONFIRM).ConfigureAwait(false);
        await SendAsync(session.OppositeOf(self).Player, Opcode.TRADE_AWAIT_DECISION).ConfigureAwait(false);
    }

    public async Task LockAsync(InGameSessionState self)
    {
        if (self.Trade is not { Joined: true } session) return;
        lock (session.Gate)
        {
            if (session.Committing) return;
            session.Exchange.Lock(session.PartyOf(self));
        }
        await SendAsync(session.OppositeOf(self).Player, Opcode.TRADE_PARTNER_LOCKED).ConfigureAwait(false);
    }

    public Task ConfirmCancelAsync(InGameSessionState self) => UnlockAsync(self, Opcode.TRADE_EDIT_AGAIN);

    public Task FinalCancelAsync(InGameSessionState self) => UnlockAsync(self, Opcode.TRADE_FINAL_EDIT_AGAIN);

    public async Task ChatAsync(InGameSessionState self, ReadOnlyMemory<byte> body)
    {
        if (self.Trade is not { Joined: true } session) return;
        await SendAsync(session.OppositeOf(self).Player, Opcode.TRADE_CHAT, body.ToArray()).ConfigureAwait(false);
    }

    public async Task ExecuteAsync(InGameSessionState self)
    {
        if (self.Trade is not { Joined: true } session || self.Character is not { } character) return;
        var sender = session.SideOf(self);
        var executor = session.OppositeOf(self);
        TradeExecutionResult decision;
        lock (session.Gate)
        {
            if (session.Committing) return;
            decision = session.Exchange.Execute(session.PartyOf(self));
            if (decision.Outcome == TradeExecution.Commit) session.Committing = true;
        }
        if (decision.Outcome == TradeExecution.Ignored) return;
        if (decision.Outcome == TradeExecution.Cancelled || executor.Player.Character is not { } partner)
        {
            Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} executes before the first checker locked, or both sides checked: cancelled");
            lock (session.Gate) session.Committing = false;
            await CloseAsync(self).ConfigureAwait(false);
            return;
        }
        var result = await _master.TradeAsync(OfferOf(partner.CharacterId, executor), OfferOf(character.CharacterId, sender), _bagCapacity, default).ConfigureAwait(false);
        if (!result.Succeeded || result.First is not { } theirs || result.Second is not { } mine)
        {
            Console.WriteLine($"{_logTag} [trade] 0x{self.PlayerEntityId:X4} with 0x{executor.Player.PlayerEntityId:X4}: store refused with code {result.Error}");
            lock (session.Gate) session.Committing = false;
            await CloseAsync(self).ConfigureAwait(false);
            return;
        }
        Detach(session);
        Settle(self, mine);
        Settle(executor.Player, theirs);
        Console.WriteLine($"{_logTag} [trade] 0x{executor.Player.PlayerEntityId:X4} and 0x{self.PlayerEntityId:X4} traded: {theirs.Changes.Count} / {mine.Changes.Count} item changes, money {theirs.Money} / {mine.Money}");
        await SendAsync(executor.Player, Opcode.TRADE_COMPLETED, TradeFrames.Settled(theirs.Money, Operations(theirs))).ConfigureAwait(false);
        await SendAsync(self, Opcode.TRADE_RECEIVED, TradeFrames.Settled(mine.Money, Operations(mine))).ConfigureAwait(false);
    }

    private async Task UnlockAsync(InGameSessionState self, Opcode reply)
    {
        if (self.Trade is not { Joined: true } session) return;
        lock (session.Gate)
        {
            if (session.Committing) return;
            session.Exchange.ReleaseLocks();
        }
        await SendAsync(self, reply).ConfigureAwait(false);
        await SendAsync(session.OppositeOf(self).Player, reply).ConfigureAwait(false);
    }

    private async Task SendUpdateAsync(TradeSession session, TradeSide changed, ushort code)
    {
        var opposite = ReferenceEquals(changed, session.Inviter) ? session.Invitee : session.Inviter;
        var changedView = View(changed);
        var oppositeView = View(opposite);
        var changedExcess = Excess(changed, opposite);
        var oppositeExcess = Excess(opposite, changed);
        await SendAsync(changed.Player, Opcode.TRADE_UPDATE, TradeFrames.Update(changedView, changedExcess, oppositeView, oppositeExcess, code)).ConfigureAwait(false);
        await SendAsync(opposite.Player, Opcode.TRADE_UPDATE, TradeFrames.Update(oppositeView, oppositeExcess, changedView, changedExcess, TradeFrames.CodeOk)).ConfigureAwait(false);
    }

    private TradeRecordView View(TradeSide side)
    {
        var bag = side.Player.Character is { } owner ? _items.GetForCharacterBySlotKind(owner.CharacterId, SlotKind.Inventory) : Array.Empty<Item>();
        var views = side.Slots.Select(slot =>
        {
            if (slot.IsEmpty) return (TradeItemView?)null;
            var stored = BagItemIds.Stored(slot.WireUid);
            if (bag.FirstOrDefault(item => item.ItemUid == stored) is not { } item) return null;
            return new TradeItemView(item.ItemClass, (uint)item.ItemIndex, BagItemIds.OnWire(item.ItemUid), (ushort)Math.Min(slot.Count, ushort.MaxValue),
                (byte)item.RefineType, item.RefineLevel, item.RefineState, item.ItemSlot);
        }).ToList();
        return new TradeRecordView(side.Ready, side.Money, views);
    }

    private ushort Excess(TradeSide side, TradeSide from)
    {
        if (side.Player.Character is not { } owner) return 0;
        var bag = _items.GetForCharacterBySlotKind(owner.CharacterId, SlotKind.Inventory);
        var leaving = side.Offered.Count(slot => bag.FirstOrDefault(item => item.ItemUid == BagItemIds.Stored(slot.WireUid)) is { } item
            && (item.ItemClass != TradeRules.CommonClass || slot.Count >= item.Stack));
        var arriving = from.Offered.Count();
        return (ushort)Math.Clamp(bag.Count - leaving + arriving - _bagCapacity, 0, ushort.MaxValue);
    }

    private bool Exchangeable(IReadOnlyList<Item> bag, TradeOfferSlot slot)
    {
        var stored = BagItemIds.Stored(slot.WireUid);
        return bag.FirstOrDefault(item => item.ItemUid == stored) is { } item && IsExchangeable(item);
    }

    public bool IsExchangeable(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_catalog.GetById(item.ItemIndex) is not { } definition) return false;
        var options = definition.Class == PropertyOptionsClass
            ? tPoseidon.Core.Game.Items.ItemComposingRules.Options(definition, _properties.ForItem(item.ItemUid))
            : definition.Options;
        return (options & NotExchangeableOption) == 0;
    }

    private static bool Holds(IReadOnlyList<Item> bag, TradeOfferSlot slot)
    {
        var stored = BagItemIds.Stored(slot.WireUid);
        return bag.FirstOrDefault(item => item.ItemUid == stored) is { } item
            && (uint)item.ItemIndex == slot.ItemId
            && slot.Count > 0
            && (item.ItemClass == TradeRules.CommonClass ? slot.Count <= item.Stack : slot.Count == 1);
    }

    private static TradeOffer OfferOf(ulong characterId, TradeSide side) => new(
        characterId,
        side.Money,
        side.Offered.Select(slot => new TradeSlot(BagItemIds.Stored(slot.WireUid), (int)slot.ItemId, (ushort)Math.Min(slot.Count, ushort.MaxValue))).ToList(),
        side.Player.Stats?.Money ?? 0);

    private void Settle(InGameSessionState player, TradeSideResult result)
    {
        if (player.Stats is { } stats) stats.GrantMoney(result.Money - stats.Money, tPoseidon.Core.Game.Stats.StatChangeSource.Trade);
        foreach (var change in result.Changes)
        {
            if (change.Kind == TradeChangeKind.Removed)
            {
                player.TimedItems.Forget(change.ItemUid);
            }
            else if (change.Kind == TradeChangeKind.Created && _items.FindByUid(change.ItemUid) is { } arrived && arrived.BreakedAt > Item.NeverBreaks)
            {
                player.TimedItems.Track(new tPoseidon.Core.Game.Items.TimedItem(arrived.ItemUid, arrived.ItemIndex, arrived.BreakedAt));
            }
        }
    }

    private List<BagOperation> Operations(TradeSideResult result) => result.Changes
        .Select(change => _items.FindByUid(change.ItemUid) is { } arrived
            ? TradeOperations.Of(change, arrived, FullProperties?.Invoke(arrived) ?? _properties.ForItem(arrived.ItemUid))
            : TradeOperations.Of(change, null, null))
        .ToList();

    private static void Detach(TradeSession session)
    {
        if (ReferenceEquals(session.Inviter.Player.Trade, session)) session.Inviter.Player.Trade = null;
        if (ReferenceEquals(session.Invitee.Player.Trade, session)) session.Invitee.Player.Trade = null;
    }

    private Task SendAsync(InGameSessionState player, Opcode opcode) => SendAsync(player, opcode, Array.Empty<byte>());

    private Task SendAsync(InGameSessionState player, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_rngGate) randKey = (byte)_rng.Next(1, 256);
        return player.SendFrameAsync(opcode, payload, randKey, default);
    }
}
