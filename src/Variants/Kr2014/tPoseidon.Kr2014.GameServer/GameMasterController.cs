using tPoseidon.Core.Game.Items;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.World;
using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Quiz;
using tPoseidon.Core.Game.Warp;
using tPoseidon.Core.Net.Dialogs;
using tPoseidon.Core.Net.Packets;
using tPoseidon.Core.Net.Social;
using tPoseidon.Kr2014.Wire;

internal sealed record GameMasterWorldActions(
    Func<InGameSessionState, SummonAreaRequest, Task<uint>> SummonMonsters,
    Func<ushort, ushort, Task<bool>> RemoveObjects,
    Func<ulong, Task<int>> RemoveOwnMonsters,
    Func<ushort, ushort, bool, Task<int?>> SetNpcActive,
    Func<ushort, Task> RefreshNpcs,
    Func<ushort, ushort, uint, ushort, bool> SetIssueItem,
    Func<InGameSessionState, uint, byte, Task<uint>> OxGiveItem,
    Func<InGameSessionState, Task> CloseShop,
    Func<ulong, Task<byte>> CloseCamp,
    Func<InGameSessionState, uint, IReadOnlyList<string>, Task> SummonNpc);

internal sealed class GameMasterController : IDisposable
{
    public const byte TeleportToZoneChangeType = 2;

    private readonly SystemServerLink _link;
    private readonly Func<ulong, InGameSessionState?> _playerById;
    private readonly Func<InGameSessionState, Task> _respawnToViewers;
    private readonly Func<InGameSessionState, Opcode, byte[], Task> _sendToViewers;
    private readonly GameMasterChat _chat;
    private readonly Func<InGameSessionState, Task> _disconnect;
    private readonly Func<InGameSessionState, Task> _announceSpeed;
    private readonly Func<InGameSessionState, Task> _applyVisibility;
    private readonly Func<InGameSessionState, uint, ushort, tPoseidon.Core.Net.Social.PresentDelivery, Task<uint>> _presentItem;
    private readonly Func<ushort, Opcode, byte[], Task> _sendToMap;
    private readonly System.Text.Encoding _text;
    private readonly string _logTag;

    public GameMasterWorldActions? World { get; set; }

    public Func<ulong, bool>? OwnsCamp { get; set; }

    public GameMasterRates Rates { get; } = new();

    public Func<IReadOnlyList<InGameSessionState>>? Players { get; init; }

    public IReadOnlyDictionary<string, string>? WordStrings { get; init; }

    public Func<ushort, ZoneGeometry?>? GeometryOf { get; init; }

    public Func<FixedRateRows>? FixedRates { get; init; }

    public Func<int, (float Exp, float Tm)>? MapEventSlots { get; init; }

    public Func<ulong, (float Exp, float Tm)>? PartySlots { get; init; }

    public Func<InGameSessionState, tPoseidon.Core.Data.InspectRequest, Task<uint>>? Inspect { get; init; }

    public Func<InGameSessionState, IReadOnlyList<ExpBoostFactors?>>? WornExpBoosts { get; init; }

    public Func<InGameSessionState, tPoseidon.Core.Data.ProfileRequest, Task<uint>>? Profile { get; init; }

    public GameMasterController(
        SystemServerLink link,
        Func<ulong, InGameSessionState?> playerById,
        Func<InGameSessionState, Task> respawnToViewers,
        Func<InGameSessionState, Opcode, byte[], Task> sendToViewers,
        GameMasterChat chat,
        Func<InGameSessionState, Task> disconnect,
        Func<InGameSessionState, Task> announceSpeed,
        Func<InGameSessionState, Task> applyVisibility,
        Func<InGameSessionState, uint, ushort, tPoseidon.Core.Net.Social.PresentDelivery, Task<uint>> presentItem,
        Func<ushort, Opcode, byte[], Task> sendToMap,
        System.Text.Encoding text,
        string logTag)
    {
        _link = link ?? throw new ArgumentNullException(nameof(link));
        _playerById = playerById ?? throw new ArgumentNullException(nameof(playerById));
        _respawnToViewers = respawnToViewers ?? throw new ArgumentNullException(nameof(respawnToViewers));
        _sendToViewers = sendToViewers ?? throw new ArgumentNullException(nameof(sendToViewers));
        _chat = chat ?? throw new ArgumentNullException(nameof(chat));
        _disconnect = disconnect ?? throw new ArgumentNullException(nameof(disconnect));
        _announceSpeed = announceSpeed ?? throw new ArgumentNullException(nameof(announceSpeed));
        _applyVisibility = applyVisibility ?? throw new ArgumentNullException(nameof(applyVisibility));
        _presentItem = presentItem ?? throw new ArgumentNullException(nameof(presentItem));
        _sendToMap = sendToMap ?? throw new ArgumentNullException(nameof(sendToMap));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
        _link.OrderReceived += OrderAsync;
        _link.ZonedOrderReceived += ZonedOrderAsync;
        _link.MessageReceived += MessageAsync;
    }

    public static byte SpawnFlagsOf(InGameSessionState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return PlayerSpawnLoginPacket.GmFlagsOf(player.GameMasterAttribute, player.GameMasterFlying, player.InMyShop);
    }

    public async Task RequestFlightAsync(InGameSessionState player, bool flying, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (await SetFlightAsync(player, flying).ConfigureAwait(false) == GameMasterFrames.AckOk) return;
        await player.SendFrameAsync(Opcode.S2C_GM_FLIGHT_REFUSED, Array.Empty<byte>(), (byte)Random.Shared.Next(1, 256), ct).ConfigureAwait(false);
    }

    public static bool IsCommand(string line) => GameMasterChat.IsCommand(line);

    public void Dispose()
    {
        _link.OrderReceived -= OrderAsync;
        _link.ZonedOrderReceived -= ZonedOrderAsync;
        _link.MessageReceived -= MessageAsync;
    }

    public async Task EnteredZoneAsync(InGameSessionState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.ExpPotion.Reset();
        foreach (var worn in WornExpBoosts?.Invoke(player) ?? Array.Empty<ExpBoostFactors?>())
        {
            player.ExpPotion.Apply(worn);
            await SendFramesAsync(player, RateSlotFrames.Pair(PotionOnlyState(player), expFirst: true), CancellationToken.None).ConfigureAwait(false);
        }
        player.ExpPotion.RefreshSlots();
        await SendRateSlotsAsync(player, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task ApplyAbilityAsync(ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (!GameMasterEventFrames.TryReadAbilityChange(payload.Span, out var stat, out var percent))
        {
            Console.WriteLine($"{_logTag} [gm] ability control dropped: {payload.Length} B");
            return;
        }
        if (!Rates.SetAbility(stat, percent)) return;
        Console.WriteLine($"{_logTag} [gm] ability control: stat {stat} +{percent}%");
        foreach (var player in Players?.Invoke() ?? Array.Empty<InGameSessionState>())
        {
            if (player.Character is null) continue;
            player.RecomputeStats?.Invoke();
            await SendAbilitiesAsync(player, ct).ConfigureAwait(false);
        }
    }

    private async Task SendAbilitiesAsync(InGameSessionState player, CancellationToken ct)
    {
        try
        {
            await player.SendFrameAsync((Opcode)GameMasterEventFrames.AbilityPercents, Rates.AbilityPacket(), (byte)Random.Shared.Next(1, 256), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or IOException or System.Net.Sockets.SocketException)
        {
            Console.WriteLine($"{_logTag} [gm] ability percentages for 0x{player.PlayerEntityId:X4} not delivered: {ex.Message}");
        }
    }

    private async Task ApplyExpAsync(ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (!GameMasterEventFrames.TryReadExpPair(payload.Span, out var expPercent, out var tmPercent))
        {
            Console.WriteLine($"{_logTag} [gm] EXP control dropped: {payload.Length} B");
            return;
        }
        if (!Rates.SetExp(expPercent, tmPercent)) return;
        Console.WriteLine($"{_logTag} [gm] EXP control: EXP +{expPercent}%, TM +{tmPercent}%");
        foreach (var player in Players?.Invoke() ?? Array.Empty<InGameSessionState>())
        {
            if (player.Character is null) continue;
            await SendRateSlotsAsync(player, ct).ConfigureAwait(false);
        }
    }

    private Task SendRateSlotsAsync(InGameSessionState player, CancellationToken ct) => SendRateSlotsAsync(player, expFirst: false, ct);

    public Task SendRateSlotsAsync(InGameSessionState player) => SendRateSlotsAsync(player, expFirst: false, CancellationToken.None);

    public async Task SendRateSlotsAsync(InGameSessionState player, bool expFirst, CancellationToken ct)
    {
        await SendFramesAsync(player, RateSlotFrames.Pair(StateOf(player), expFirst), ct).ConfigureAwait(false);
    }

    public async Task SendPartySlotsAsync(IReadOnlyList<ulong> characterIds)
    {
        ArgumentNullException.ThrowIfNull(characterIds);
        foreach (var characterId in characterIds)
        {
            if (_playerById(characterId) is { Character: not null } member) await SendRateSlotsAsync(member, expFirst: false, CancellationToken.None).ConfigureAwait(false);
        }
    }

    public Task ApplyExpBoostAsync(InGameSessionState player, ExpBoostFactors? row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.ExpPotion.Apply(row);
        return SendFramesAsync(player, RateSlotFrames.Pair(StateOf(player), expFirst: true), ct);
    }

    public Task ReleaseExpBoostAsync(InGameSessionState player, bool rowFound, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.ExpPotion.Release(rowFound);
        return SendFramesAsync(player, RateSlotFrames.Pair(StateOf(player), expFirst: true), ct);
    }

    private static RateSlotState PotionOnlyState(InGameSessionState player)
    {
        var potion = player.ExpPotion.Slots;
        return new RateSlotState(0f, 0f, 0f, default, false, potion.ExpSlot, potion.TmSlot, 0f, 0f, 0f, 0f, 0f);
    }

    private RateSlotState StateOf(InGameSessionState player)
    {
        var mapRates = MapEventSlots?.Invoke(player.MapId) ?? (0f, 0f);
        (float Exp, float Tm) partyRates = player.Character is { } character && PartySlots is { } partySlots ? partySlots(character.CharacterId) : (0f, 0f);
        var potion = player.ExpPotion.Slots;
        return new RateSlotState(
            partyRates.Exp,
            partyRates.Tm,
            player.GuildBonusRatio,
            FixedRates?.Invoke() ?? default,
            player.Character?.IsMember == true,
            potion.ExpSlot,
            potion.TmSlot,
            Rates.ExpSlotRate,
            Rates.TmSlotRate,
            tPoseidon.Core.Game.Fortune.FortuneRules.ExpRate(player.Fortune?.ActiveExp ?? 0),
            mapRates.Exp,
            mapRates.Tm);
    }

    private async Task SendFramesAsync(InGameSessionState player, IReadOnlyList<(Opcode Opcode, byte[] Payload)> frames, CancellationToken ct)
    {
        try
        {
            foreach (var (opcode, payload) in frames)
            {
                await player.SendFrameAsync(opcode, payload, (byte)Random.Shared.Next(1, 256), ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or IOException or System.Net.Sockets.SocketException)
        {
            Console.WriteLine($"{_logTag} [gm] rate slots for 0x{player.PlayerEntityId:X4} not delivered: {ex.Message}");
        }
    }

    private Task MessageAsync(ushort opcode, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        switch (opcode)
        {
            case GameMasterEventFrames.ExpApply:
                return ApplyExpAsync(payload, ct);
            case GameMasterEventFrames.AbilityApply:
                return ApplyAbilityAsync(payload, ct);
            case GameMasterFrames.KickCharacter:
                if (!GameMasterFrames.TryReadKick(payload.Span, out var kickedId) || _playerById(kickedId) is not { } kicked)
                {
                    Console.WriteLine($"{_logTag} [gm] kick dropped: {payload.Length} B or character not on this server");
                    return Task.CompletedTask;
                }
                Console.WriteLine($"{_logTag} [gm] 0x{kickedId:X} kicked");
                return _disconnect(kicked);
            case GameMasterFrames.LinkChatReply:
                if (!GameMasterFrames.TryReadChatLine(payload.Span, _text, out var gmId, out var line)
                    || _playerById(gmId) is not { Character: { } gmCharacter } gm)
                {
                    return Task.CompletedTask;
                }
                return gm.SendFrameAsync((Opcode)ChatFrames.Said, ChatFrames.Line(gm.PlayerEntityId, gmCharacter.Name, line, _text), (byte)Random.Shared.Next(1, 256), ct);
            default:
                return Task.CompletedTask;
        }
    }

    public async Task JudgeOxPlayersAsync(ushort mapId, byte answer, CancellationToken ct)
    {
        if (GeometryOf?.Invoke(mapId) is not { } geometry) return;
        foreach (var player in Players?.Invoke() ?? Array.Empty<InGameSessionState>())
        {
            if (player.MapId != mapId) continue;
            switch (OxQuizRules.Judge(OxQuizRules.FloorAt(geometry, player.PlayerX, player.PlayerY), answer))
            {
                case OxVerdict.Right:
                    await player.SendFrameAsync((Opcode)GameMasterFrames.OxAnswerSound, Array.Empty<byte>(), (byte)Random.Shared.Next(1, 256), ct).ConfigureAwait(false);
                    break;
                case OxVerdict.Wrong when player is { RequestZoneChange: { } sendOut, Character: { } character }:
                    await sendOut(new ZoneChangeRequest(RestartArrival.NormalizeReturnMap(character.Home), TeleportArrival.ChangeZoneType, null, OxQuizRules.WrongSideDelay), ct).ConfigureAwait(false);
                    break;
            }
        }
    }

    private Task AcknowledgeAsync(OfficerOrder order, ushort report, uint result, CancellationToken ct) =>
        _link.ReportAsync(order with { OrderType = report, Data = GameMasterFrames.AckResult(result) }, ct);

    private async Task ZonedOrderAsync(ushort zone, OfficerOrder order, CancellationToken ct)
    {
        if (World is null) return;
        switch (order.OrderType)
        {
            case GameMasterFrames.OrderNpcOnOff when GameMasterFrames.TryReadNpcOnOff(order.Data, out var on, out var npcId):
                var chrType = await World.SetNpcActive(zone, npcId, on).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} [gm] NPC {npcId} on zone {zone} {(on ? "activated" : "deactivated")}: {(chrType is null ? "not found" : "done")}");
                var ack = new GameMasterFrames.NpcOnOffAck(on, chrType is null ? 1u : GameMasterFrames.AckOk, npcId, zone, (uint)(chrType ?? 0));
                await _link.ReportAsync(order with { OrderType = GameMasterFrames.ReportNpcOnOff, Data = GameMasterFrames.NpcOnOffAckBody(ack) }, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderNpcRefresh:
                await World.RefreshNpcs(zone).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} [gm] NPC activation refreshed on zone {zone}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportNpcRefresh, GameMasterFrames.AckOk, ct).ConfigureAwait(false);
                break;
        }
    }

    private async Task OrderAsync(OfficerOrder order, CancellationToken ct)
    {
        switch (order.OrderType)
        {
            case GameMasterFrames.OrderSetGmAttribute:
                await SetGmAttributeAsync(order).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderLearnSkill when GameMasterFrames.TryReadLearnSkillOrder(order.Data, out var learnerId, out var learnedSkill, out var learnedLevel):
                var learnResult = _playerById(learnerId) is { GrantSkill: { } grantSkill }
                    ? await grantSkill(learnedSkill, learnedLevel, ct).ConfigureAwait(false)
                    : GameMasterFrames.AckLearnNotOnline;
                Console.WriteLine($"{_logTag} [gm] skill {learnedSkill} level {learnedLevel} for 0x{learnerId:X}: {(learnResult == GameMasterFrames.AckOk ? "granted" : $"refused ({learnResult})")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportLearnSkill, learnResult, ct).ConfigureAwait(false);
                break;
            case GameMasterProfileFrames.OrderProfile when GameMasterProfileFrames.TryReadProfileOrder(order.Data, out var profiledId, out var profileRequest):
                uint profileResult;
                if (_playerById(profiledId) is not { } profiled || Profile is not { } profileOnline)
                {
                    Console.WriteLine($"{_logTag} [gm] profile {profileRequest.Op} for 0x{profiledId:X}: not on this server");
                    profileResult = (uint)tPoseidon.Core.Data.ProfileError.NotHere;
                }
                else
                {
                    try
                    {
                        profileResult = await profileOnline(profiled, profileRequest).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        Console.Error.WriteLine($"{_logTag} [gm] profile {profileRequest.Op} for 0x{profiledId:X} failed: {ex.GetType().Name}: {ex.Message}");
                        profileResult = (uint)tPoseidon.Core.Data.ProfileError.StoreFailed;
                    }
                }
                Console.WriteLine($"{_logTag} [gm] profile {profileRequest.Op} for 0x{profiledId:X}: {(profileResult == GameMasterFrames.AckOk ? "done" : $"refused ({profileResult})")}");
                await AcknowledgeAsync(order, GameMasterProfileFrames.ReportProfile, profileResult, ct).ConfigureAwait(false);
                if (profileResult == GameMasterFrames.AckOk && profileRequest.Op is tPoseidon.Core.Data.ProfileOp.LowerLevel or tPoseidon.Core.Data.ProfileOp.LowerTmLevel && _playerById(profiledId) is { } relogged)
                {
                    await _disconnect(relogged).ConfigureAwait(false);
                }
                break;
            case GameMasterFrames.OrderSetLevel when GameMasterFrames.TryReadSetLevelOrder(order.Data, out var levelledId, out var targetLevel):
                var levelResult = _playerById(levelledId) is { SetLevel: { } setLevel }
                    ? await setLevel(targetLevel, ct).ConfigureAwait(false)
                    : GameMasterFrames.AckLevelNotOnline;
                Console.WriteLine($"{_logTag} [gm] level {targetLevel} for 0x{levelledId:X}: {(levelResult == GameMasterFrames.AckOk ? "set" : $"refused ({levelResult})")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportSetLevel, levelResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSetTmLevel when GameMasterFrames.TryReadSetLevelOrder(order.Data, out var tmLevelledId, out var targetTmLevel):
                var tmLevelResult = _playerById(tmLevelledId) is { SetTmLevel: { } setTmLevel }
                    ? await setTmLevel(targetTmLevel, ct).ConfigureAwait(false)
                    : GameMasterFrames.AckLevelNotOnline;
                Console.WriteLine($"{_logTag} [gm] TM level {targetTmLevel} for 0x{tmLevelledId:X}: {(tmLevelResult == GameMasterFrames.AckOk ? "set" : $"refused ({tmLevelResult})")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportSetTmLevel, tmLevelResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderGiveGuardian when GameMasterFrames.TryReadGiveGuardianOrder(order.Data, out var giftedId, out var giftedUid, out _, out var giftedFirst):
                var guardianGiftResult = _playerById(giftedId) is { GiveGuardian: { } giveGuardian }
                    ? await giveGuardian(giftedUid, giftedFirst, ct).ConfigureAwait(false)
                    : GameMasterFrames.AckGuardianNotLoaded;
                Console.WriteLine($"{_logTag} [gm] guardian {giftedUid} for 0x{giftedId:X}: {(guardianGiftResult == GameMasterFrames.AckOk ? "shown" : $"saved, not shown ({guardianGiftResult})")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportGiveGuardian, guardianGiftResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderRemoveGuardian when GameMasterFrames.TryReadRemoveGuardianOrder(order.Data, out var strippedId, out var strippedUid, out _, out var strippedNoneLeft):
                var guardianRemovalResult = _playerById(strippedId) is { RemoveGuardian: { } removeGuardian }
                    ? await removeGuardian(strippedUid, strippedNoneLeft, ct).ConfigureAwait(false)
                    : GameMasterFrames.AckGuardianNotLoaded;
                Console.WriteLine($"{_logTag} [gm] guardian {strippedUid} removed from 0x{strippedId:X}: {(guardianRemovalResult == GameMasterFrames.AckOk ? "shown" : $"saved, not shown ({guardianRemovalResult})")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportRemoveGuardian, guardianRemovalResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderInspect when GameMasterFrames.TryReadInspectOrder(order.Data, out var inspectedId, out var inspectRequest):
                uint inspectResult;
                if (_playerById(inspectedId) is not { } inspected || Inspect is not { } inspectOnline)
                {
                    Console.WriteLine($"{_logTag} [gm] inspect {inspectRequest.Op} for 0x{inspectedId:X}: not on this server");
                    inspectResult = (uint)tPoseidon.Core.Data.InspectError.NotHere;
                }
                else
                {
                    try
                    {
                        inspectResult = await inspectOnline(inspected, inspectRequest).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        Console.Error.WriteLine($"{_logTag} [gm] inspect {inspectRequest.Op} for 0x{inspectedId:X} failed: {ex.GetType().Name}: {ex.Message}");
                        inspectResult = (uint)tPoseidon.Core.Data.InspectError.StoreFailed;
                    }
                }
                Console.WriteLine($"{_logTag} [gm] inspect {inspectRequest.Op} {inspectRequest.Place} for 0x{inspectedId:X}: {(inspectResult == GameMasterFrames.AckOk ? "done" : $"refused ({inspectResult})")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportInspect, inspectResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSetFlight when GameMasterFrames.TryReadToggle(order.Data, out var flying):
                if (_playerById(order.CharacterId) is not { } flyer)
                {
                    await AcknowledgeAsync(order, GameMasterFrames.ReportSetFlight, GameMasterFrames.AckFlightNotInGame, ct).ConfigureAwait(false);
                    return;
                }
                var flightResult = await SetFlightAsync(flyer, flying).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} [gm] 0x{order.CharacterId:X} flying form {(flying ? "on" : "off")}: {(flightResult == GameMasterFrames.AckOk ? "done" : $"refused ({flightResult})")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportSetFlight, flightResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSuperRun when GameMasterFrames.TryReadSuperRun(order.Data, out var speed):
                if (_playerById(order.CharacterId) is not { } runner) return;
                runner.GameMasterSpeed = Math.Clamp(speed, (uint)GameMasterFrames.NormalSpeed, (uint)GameMasterFrames.MaxSpeed);
                Console.WriteLine($"{_logTag} [gm] 0x{order.CharacterId:X} speed x{runner.GameMasterSpeed}");
                await _announceSpeed(runner).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderPresentItem when GameMasterFrames.TryReadPresent(order.Data, out var receiverId, out var itemId, out var itemCount, out var delivery):
                if (_playerById(receiverId) is not { } receiver)
                {
                    Console.WriteLine($"{_logTag} [gm] present item {itemId} x{itemCount} for 0x{receiverId:X}: not on this server");
                    await AcknowledgeAsync(order, GameMasterFrames.ReportPresentItem, GameMasterFrames.AckPresentNoReceiver, ct).ConfigureAwait(false);
                    return;
                }
                uint presentResult;
                try
                {
                    presentResult = await _presentItem(receiver, itemId, itemCount, delivery).ConfigureAwait(false);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    Console.Error.WriteLine($"{_logTag} [gm] present item {itemId} x{itemCount} for 0x{receiverId:X} failed: {ex.GetType().Name}: {ex.Message}");
                    presentResult = GameMasterFrames.AckFailed;
                }
                await AcknowledgeAsync(order, GameMasterFrames.ReportPresentItem, presentResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderOxQuestion:
                if (_playerById(order.CharacterId) is not { } asker || !ItemGiveFrames.OxMaps.Contains(asker.MapId)) return;
                var question = GameMasterFrames.ReadQuestion(order.Data, _text);
                Console.WriteLine($"{_logTag} [gm] OX question on map {asker.MapId}: \"{question}\"");
                if (GameMasterFrames.IsOxTimerQuestion(question))
                    await _sendToMap(asker.MapId, (Opcode)GameMasterFrames.OxTimerSound, Array.Empty<byte>()).ConfigureAwait(false);
                else
                    await _sendToMap(asker.MapId, (Opcode)GameMasterFrames.OxNotice, GameMasterFrames.OxNoticePacket(question, _text)).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderOxGiveItem when GameMasterFrames.TryReadOxGift(order.Data, out var giftItem, out var giftCount):
                if (World is null) return;
                if (_playerById(order.CharacterId) is not { } giver)
                {
                    await AcknowledgeAsync(order, GameMasterFrames.ReportOxGiveItem, GameMasterFrames.AckNoGameMaster, ct).ConfigureAwait(false);
                    return;
                }
                var giftResult = await World.OxGiveItem(giver, giftItem, giftCount).ConfigureAwait(false);
                await AcknowledgeAsync(order, GameMasterFrames.ReportOxGiveItem, giftResult, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderOxAnswer when order.Data.Length >= 1:
                if (_playerById(order.CharacterId) is not { } revealer || !ItemGiveFrames.OxMaps.Contains(revealer.MapId)) return;
                if (WordStrings is null || !WordStrings.TryGetValue(WordStringTable.Answer, out var answerWord))
                {
                    Console.WriteLine($"{_logTag} [gm] OX answer {order.Data[0]} on map {revealer.MapId}: no {WordStringTable.Answer} text in the libconfig");
                    return;
                }
                Console.WriteLine($"{_logTag} [gm] OX answer {order.Data[0]} on map {revealer.MapId}");
                await _sendToMap(revealer.MapId, (Opcode)GameMasterFrames.OxNotice, GameMasterFrames.OxNoticePacket(GameMasterFrames.OxAnswerText(answerWord, order.Data[0]), _text)).ConfigureAwait(false);
                await JudgeOxPlayersAsync(revealer.MapId, order.Data[0], ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderCharInfo when GameMasterFrames.TryReadCharacterId(order.Data, out var subjectId):
                var info = _playerById(subjectId) is { Character: { } subject } subjectState
                    ? new GameMasterFrames.CharacterInfo(subject.Name, subject.CharacterId, subjectState.MapId, subject.Level, subject.Money, false, OwnsCamp?.Invoke(subject.CharacterId) ?? false)
                    : new GameMasterFrames.CharacterInfo(string.Empty, subjectId, 0, 0, 0, true, false);
                await _link.ReportAsync(order with { OrderType = GameMasterFrames.ReportCharInfo, Data = GameMasterFrames.CharInfoReport(info, _text) }, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSetMusic:
                if (_playerById(order.CharacterId) is not { } composer || World is null) return;
                var music = GameMasterFrames.ReadMusicName(order.Data, _text);
                Console.WriteLine($"{_logTag} [gm] music '{music}' on map {composer.MapId}");
                await _sendToMap(composer.MapId, (Opcode)GameMasterFrames.MusicChange, GameMasterFrames.MusicPacket(music, _text)).ConfigureAwait(false);
                await AcknowledgeAsync(order, GameMasterFrames.ReportSetMusic, GameMasterFrames.AckOk, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSummonMonster when GameMasterFrames.TryReadSummon(order.Data, out var summonType, out var summonZone, out var summonCount):
                if (_playerById(order.CharacterId) is not { } summoner || World is null) return;
                if (!GameMasterFrames.IsSummonableMonster(summonType) || summonZone >= GameMasterFrames.ZoneLimit)
                {
                    Console.WriteLine($"{_logTag} [gm] summon {summonType} in zone {summonZone} refused");
                    await AcknowledgeAsync(order, GameMasterFrames.ReportSummonMonster, summonZone >= GameMasterFrames.ZoneLimit ? GameMasterFrames.AckBadZone : GameMasterFrames.AckBadMonsterType, ct).ConfigureAwait(false);
                    return;
                }
                var zoneRequest = new SummonAreaRequest(summonType, summonCount, 0, summonZone == 0 ? SummonAnchor.GameMaster : SummonAnchor.MapArrival, (ushort)summonZone, 0, 0);
                await AcknowledgeAsync(order, GameMasterFrames.ReportSummonMonster, await World.SummonMonsters(summoner, zoneRequest).ConfigureAwait(false), ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSummonMonsterArea when GameMasterFrames.TryReadSummonArea(order.Data, out var areaRequest):
                if (_playerById(order.CharacterId) is not { } areaSummoner || World is null) return;
                if (!GameMasterFrames.IsSummonableMonster(areaRequest.ChrType) || areaRequest.Map >= GameMasterFrames.ZoneLimit)
                {
                    Console.WriteLine($"{_logTag} [gm] summon {areaRequest.ChrType} on map {areaRequest.Map} refused");
                    await AcknowledgeAsync(order, GameMasterFrames.ReportSummonMonster, areaRequest.Map >= GameMasterFrames.ZoneLimit ? GameMasterFrames.AckBadZone : GameMasterFrames.AckBadMonsterType, ct).ConfigureAwait(false);
                    return;
                }
                await AcknowledgeAsync(order, GameMasterFrames.ReportSummonMonster, await World.SummonMonsters(areaSummoner, areaRequest).ConfigureAwait(false), ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderRemoveOwnMonsters:
                if (World is null) return;
                var ownRemoved = await World.RemoveOwnMonsters(order.CharacterId).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} [gm] 0x{order.CharacterId:X} removed {ownRemoved} monster(s) it spawned");
                await AcknowledgeAsync(order, GameMasterFrames.ReportRemoveObject, ownRemoved > 0 ? GameMasterFrames.AckOk : GameMasterFrames.AckRemoveObjectFailed, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSummonNpc when GameMasterFrames.TryReadSummonNpc(order.Data, _text, out var npcType, out var npcLines):
                if (World is null) return;
                if (_playerById(order.CharacterId) is not { } npcSummoner)
                {
                    await AcknowledgeAsync(order, GameMasterFrames.ReportSummonNpc, GameMasterFrames.AckSummonNpcNoGameMaster, ct).ConfigureAwait(false);
                    return;
                }
                await World.SummonNpc(npcSummoner, npcType, npcLines).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} [gm] summon NPC {npcType} with {npcLines.Count} line(s) on map {npcSummoner.MapId}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportSummonNpc, GameMasterFrames.AckOk, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderSetIssueItem when GameMasterFrames.TryReadIssueItem(order.Data, out var issuer, out var issuedItem, out var issuedCount):
                if (_playerById(order.CharacterId) is not { } issuingGm || World is null) return;
                var issued = World.SetIssueItem(issuingGm.MapId, issuer, issuedItem, issuedCount);
                Console.WriteLine($"{_logTag} [gm] issue item {issuedItem} x{issuedCount} on NPC {issuer} (map {issuingGm.MapId}): {(issued ? "set" : "no such NPC")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportSetIssueItem, issued ? GameMasterFrames.AckOk : GameMasterFrames.AckNoSuchNpc, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderRemoveObject when GameMasterFrames.TryReadObjectId(order.Data, out var removedId):
                if (_playerById(order.CharacterId) is not { } remover || World is null) return;
                var removedAnswered = await World.RemoveObjects(remover.MapId, removedId).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} [gm] remove object {removedId} on map {remover.MapId}: {(removedAnswered ? "ok" : "no such object")}");
                await AcknowledgeAsync(order, GameMasterFrames.ReportRemoveObject, removedAnswered ? GameMasterFrames.AckOk : GameMasterFrames.AckRemoveObjectFailed, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderRemovePersonalShop when GameMasterFrames.TryReadCharacterId(order.Data, out var shopKeeperId):
                if (World is null) return;
                var shopResult = GameMasterFrames.PersonalShopMissing;
                if (_playerById(shopKeeperId) is { } keeper)
                {
                    Console.WriteLine($"{_logTag} [gm] closes the personal shop of 0x{shopKeeperId:X}");
                    await World.CloseShop(keeper).ConfigureAwait(false);
                    shopResult = GameMasterFrames.PersonalShopClosed;
                }
                else
                {
                    Console.WriteLine($"{_logTag} [gm] personal shop of 0x{shopKeeperId:X}: owner not on this server");
                }
                await _link.ReportAsync(order with { OrderType = GameMasterFrames.ReportRemovePersonalShop, Data = GameMasterFrames.PersonalShopReport(shopKeeperId, shopResult) }, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderRemoveMyCamp when GameMasterFrames.TryReadCharacterId(order.Data, out var campOwnerId):
                if (World is null) return;
                var campResult = await World.CloseCamp(campOwnerId).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} [gm] My Camp of 0x{campOwnerId:X}: {(campResult == GameMasterFrames.MyCampRemoved ? "closed" : $"refused (code {campResult})")}");
                await _link.ReportAsync(order with { OrderType = GameMasterFrames.ReportRemoveMyCamp, Data = GameMasterFrames.MyCampReport(campOwnerId, campResult) }, ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderImmortal when GameMasterFrames.TryReadToggle(order.Data, out var immortal):
                if (_playerById(order.CharacterId) is not { } protectedPlayer) return;
                protectedPlayer.GameMasterImmortal = immortal;
                Console.WriteLine($"{_logTag} [gm] 0x{order.CharacterId:X} immortal {(immortal ? "on" : "off")}");
                break;
            case GameMasterFrames.OrderColorChat when GameMasterFrames.TryReadToggle(order.Data, out var colourChat):
                if (_playerById(order.CharacterId) is not { } colourSpeaker) return;
                colourSpeaker.GameMasterColorChat = colourChat;
                Console.WriteLine($"{_logTag} [gm] 0x{order.CharacterId:X} colour chat {(colourChat ? "on" : "off")}");
                break;
            case GameMasterFrames.OrderInvisible when GameMasterFrames.TryReadToggle(order.Data, out var invisible):
                if (_playerById(order.CharacterId) is not { } hidden) return;
                if (hidden.GameMasterInvisible == invisible) return;
                hidden.GameMasterInvisible = invisible;
                Console.WriteLine($"{_logTag} [gm] 0x{order.CharacterId:X} invisible {(invisible ? "on" : "off")}");
                await _applyVisibility(hidden).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderTeleportToZone when GameMasterFrames.TryReadZone(order.Data, out var zone):
                if (_playerById(order.CharacterId) is not { RequestZoneChange: { } toZone } moved)
                {
                    Console.WriteLine($"{_logTag} [gm] teleport 0x{order.CharacterId:X} to zone {zone}: not on this server");
                    return;
                }
                if (moved.MapId == zone)
                {
                    Console.WriteLine($"{_logTag} [gm] teleport 0x{order.CharacterId:X} to zone {zone}: already there");
                    await _link.ReportAsync(order with { OrderType = GameMasterFrames.ReportTeleportToZone, Data = GameMasterFrames.ReportCode(0) }, ct).ConfigureAwait(false);
                    return;
                }
                Console.WriteLine($"{_logTag} [gm] teleport 0x{order.CharacterId:X} to zone {zone}");
                await toZone(new ZoneChangeRequest(zone, TeleportToZoneChangeType, null, TimeSpan.Zero), ct).ConfigureAwait(false);
                break;
            case GameMasterFrames.OrderTeleportToChr when GameMasterFrames.TryReadChrToChr(order.Data, out var whoId, out var toId, out var relayZone, out var relayX, out var relayY):
                if (relayZone != 0)
                {
                    if (_playerById(whoId) is not { RequestZoneChange: { } relayed })
                    {
                        Console.WriteLine($"{_logTag} [gm] relayed teleport of 0x{whoId:X}: character is not on this server");
                        return;
                    }
                    Console.WriteLine($"{_logTag} [gm] relayed teleport 0x{whoId:X} to 0x{toId:X}: zone {relayZone} ({relayX},{relayY})");
                    await relayed(new ZoneChangeRequest(relayZone, TeleportArrival.ChangeZoneType, null, TimeSpan.Zero, (relayX, relayY)), ct).ConfigureAwait(false);
                    await _link.ReportAsync(order with { CharacterId = toId, OrderType = GameMasterFrames.ReportTeleportToChr, Data = GameMasterFrames.TeleportToChrReport(whoId, toId, relayZone, GameMasterFrames.TeleportToChrDone, relayX, relayY) }, ct).ConfigureAwait(false);
                    return;
                }
                if (_playerById(toId) is not { } anchor)
                {
                    Console.WriteLine($"{_logTag} [gm] teleport 0x{whoId:X} to 0x{toId:X}: target is not on this server");
                    return;
                }
                if (_playerById(whoId) is not { RequestZoneChange: { } toChr })
                {
                    Console.WriteLine($"{_logTag} [gm] teleport 0x{whoId:X} to 0x{toId:X}: handing over to the server of 0x{whoId:X}");
                    await _link.SendAsync(GameMasterFrames.LinkTeleportRelay, GameMasterFrames.ChrToChr(whoId, toId, anchor.MapId, anchor.PlayerX, anchor.PlayerY), ct).ConfigureAwait(false);
                    return;
                }
                Console.WriteLine($"{_logTag} [gm] teleport 0x{whoId:X} to 0x{toId:X}: zone {anchor.MapId} ({anchor.PlayerX},{anchor.PlayerY})");
                await toChr(new ZoneChangeRequest(anchor.MapId, TeleportArrival.ChangeZoneType, null, TimeSpan.Zero, (anchor.PlayerX, anchor.PlayerY)), ct).ConfigureAwait(false);
                await _link.ReportAsync(order with { CharacterId = toId, OrderType = GameMasterFrames.ReportTeleportToChr, Data = GameMasterFrames.TeleportToChrReport(whoId, toId, anchor.MapId, GameMasterFrames.TeleportToChrDone, anchor.PlayerX, anchor.PlayerY) }, ct).ConfigureAwait(false);
                break;
        }
    }

    private async Task<uint> SetFlightAsync(InGameSessionState player, bool flying)
    {
        if (!player.GameMasterAttribute) return GameMasterFrames.AckFlightNoGmFlag;
        player.GameMasterFlying = flying;
        await _sendToViewers(player, Opcode.S2C_GM_FLIGHT, GameMasterFlightFrames.Changed(player.PlayerEntityId, flying)).ConfigureAwait(false);
        return GameMasterFrames.AckOk;
    }

    private async Task SetGmAttributeAsync(OfficerOrder order)
    {
        if (!GameMasterFrames.TryReadGmAttribute(order.Data, out var on))
        {
            Console.WriteLine($"{_logTag} [gm] set-GM order for 0x{order.CharacterId:X} dropped: {order.Data.Length} B");
            return;
        }
        if (_playerById(order.CharacterId) is not { } player)
        {
            Console.WriteLine($"{_logTag} [gm] set-GM order for 0x{order.CharacterId:X}: character is not on this server");
            if (on) await _link.ReportAsync(order with { OrderType = GameMasterFrames.ReportSetGmAttribute, Data = GameMasterFrames.ReportCode(GameMasterFrames.GmAttributeReportMissing) }, CancellationToken.None).ConfigureAwait(false);
            return;
        }
        player.GameMasterAttribute = on;
        if (!on) player.GameMasterFlying = false;
        if (!on && player.MyCampReturn is null && player.ReleaseWornSlot is { } releaseWorn) await releaseWorn(tPoseidon.Core.Data.EquipmentSlot.Drill, CancellationToken.None).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [gm] 0x{order.CharacterId:X} GM attribute {(on ? "set" : "cleared")}");
        if (player.SwapGmSkills is { } swapSkills) await swapSkills(on, CancellationToken.None).ConfigureAwait(false);
        if (player.Character is not null) await _respawnToViewers(player).ConfigureAwait(false);
        if (on) await _link.ReportAsync(order with { OrderType = GameMasterFrames.ReportSetGmAttribute, Data = GameMasterFrames.ReportCode(GameMasterFrames.GmAttributeReportOk) }, CancellationToken.None).ConfigureAwait(false);
    }
}
