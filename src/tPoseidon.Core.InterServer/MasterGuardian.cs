using tPoseidon.Core.Data;

namespace tPoseidon.Core.InterServer;

public sealed class MasterGuardian
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly Func<MasterServerClient?> _client;
    private readonly ushort _selfIndex;
    private readonly Action<string> _log;
    private readonly MasterChannel _channel;

    public MasterGuardian(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _selfIndex = selfIndex;
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _channel = new MasterChannel(client, selfIndex, "guardian", log);
    }

    public Task SaveStateAsync(ulong charUid, GuardianStateUpdate update, CancellationToken ct) =>
        _channel.SendAsync(charUid, InterServerOpcode.CcmdGuardianState, GuardianMessages.EncodeStateUpdate(charUid, update), ct);

    public Task SaveStatusAsync(ulong charUid, GuardianStatusUpdate update, CancellationToken ct) =>
        _channel.SendAsync(charUid, InterServerOpcode.CcmdGuardianStatus, GuardianMessages.EncodeStatus(charUid, update), ct);

    public Task SaveCheckedAsync(ulong charUid, GuardianState loaded, GuardianState checkedState, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(checkedState);
        if (loaded.SkillPoint == checkedState.SkillPoint && loaded.StatPoints.SequenceEqual(checkedState.StatPoints)) return Task.CompletedTask;
        return SaveStatusAsync(charUid, new GuardianStatusUpdate(checkedState.GuardianUid, checkedState.Level, checkedState.SkillPoint, checkedState.StatPoints), ct);
    }

    public async Task<GuardianLogin?> LoadAsync(ulong charUid, CancellationToken ct)
    {
        var reply = await CallAsync(charUid, InterServerOpcode.TpGuardianLoad, InterServerOpcode.TpGuardianLoadAckOk,
            InterServerOpcode.TpGuardianLoadAckCancel, [], ct).ConfigureAwait(false);
        return reply is { Ok: true } answer ? GuardianMessages.DecodeLogin(answer.Body) : null;
    }

    public async Task<GuardianGiftResult> GiveAsync(GuardianGift gift, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(gift);
        var reply = await CallAsync(gift.CharacterId, InterServerOpcode.TpGuardianGive, InterServerOpcode.TpGuardianGiveAckOk,
            InterServerOpcode.TpGuardianGiveAckCancel, GuardianGiftMessages.EncodeGift(gift), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => GuardianGiftMessages.DecodeResult(answer.Body),
            { Ok: false } => GuardianGiftResult.Refused(GuardianGiftError.StoreFailed),
            null => GuardianGiftResult.Refused(GuardianGiftError.NoMaster),
        };
    }

    public async Task<GuardianRemoval> RemoveAsync(ulong characterId, byte slotNum, int summonSkillId, CancellationToken ct)
    {
        var reply = await CallAsync(characterId, InterServerOpcode.TpGuardianRemove, InterServerOpcode.TpGuardianRemoveAckOk,
            InterServerOpcode.TpGuardianRemoveAckCancel, GuardianGiftMessages.EncodeRemove(slotNum, summonSkillId), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => GuardianGiftMessages.DecodeRemoval(answer.Body),
            { Ok: false } => GuardianRemoval.Refused(GuardianGiftError.StoreFailed),
            null => GuardianRemoval.Refused(GuardianGiftError.NoMaster),
        };
    }

    public async Task<GuardianState?> EquipAsync(ulong charUid, ulong guardianUid, CancellationToken ct)
    {
        var reply = await CallAsync(charUid, InterServerOpcode.CcmdGuardianEquip, InterServerOpcode.CcmdGuardianEquipAckOk,
            InterServerOpcode.CcmdGuardianEquipAckCancel, GuardianMessages.EncodeUid(guardianUid), ct).ConfigureAwait(false);
        return reply is { Ok: true } answer ? GuardianMessages.DecodeState(answer.Body) : null;
    }

    public async Task<bool> OrderAsync(ulong charUid, GuardianOrderChange change, CancellationToken ct)
    {
        var reply = await CallAsync(charUid, InterServerOpcode.CcmdGuardianOrder, InterServerOpcode.CcmdGuardianOrderAckOk,
            InterServerOpcode.CcmdGuardianOrderAckCancel, GuardianMessages.EncodeOrder(change), ct).ConfigureAwait(false);
        return reply is { Ok: true };
    }

    private static List<EquipUpgradeItem> WithBagSlots(GuardianCardSave save, IReadOnlyList<EquipUpgradeItem> answered) =>
        answered.Select(item => save.Items.Items.FirstOrDefault(sent => sent.ItemUid == item.ItemUid) is { } sent ? item with { Slot = sent.Slot } : item).ToList();

    public async Task<EquipStatusUpgradeResult> SaveCardsAsync(ulong charUid, GuardianCardSave save, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(save);
        var reply = await CallAsync(charUid, InterServerOpcode.CcmdGuardianCards, InterServerOpcode.CcmdGuardianCardsAckOk,
            InterServerOpcode.CcmdGuardianCardsAckCancel, GuardianMessages.EncodeCardSave(save), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => new EquipStatusUpgradeResult(EquipStatusUpgradeRules.Ok, 0, WithBagSlots(save, GuardianMessages.DecodeCardAnswer(answer.Body))),
            _ => EquipStatusUpgradeResult.Refused(EquipStatusUpgradeRules.StoreFailed),
        };
    }

    public async Task<EquipStatusUpgradeResult> EquipRuneAsync(ulong charUid, GuardianRuneEquip equip, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(equip);
        var reply = await CallAsync(charUid, InterServerOpcode.IcmdGuardianRuneStoneEquip, InterServerOpcode.IcmdGuardianRuneStoneEquipAckOk,
            InterServerOpcode.IcmdGuardianRuneStoneEquipAckCancel, GuardianMessages.EncodeRuneEquip(equip), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => EquipStatusUpgradeMessages.DecodeResult(answer.Body),
            { Ok: false } refused => EquipStatusUpgradeResult.Refused(EquipStatusUpgradeMessages.DecodeError(refused.Body)),
            null => EquipStatusUpgradeResult.Refused(EquipStatusUpgradeRules.StoreFailed),
        };
    }

    public async Task<GuardianSlotExtendOutcome> ExtendSlotsAsync(ulong charUid, GuardianSlotExtend request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reply = await CallAsync(charUid, InterServerOpcode.IcmdGuardianSlotExtend, InterServerOpcode.IcmdGuardianSlotExtendAckOk,
            InterServerOpcode.IcmdGuardianSlotExtendAckCancel, GuardianMessages.EncodeSlotExtend(request), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => new GuardianSlotExtendOutcome(GuardianMessages.DecodeSlotExtendResult(answer.Body), 0),
            { Ok: false } refused => new GuardianSlotExtendOutcome(null, EquipStatusUpgradeMessages.DecodeError(refused.Body)),
            null => new GuardianSlotExtendOutcome(null, EquipStatusUpgradeRules.StoreFailed),
        };
    }

    public async Task<EquipStatusUpgradeResult> RenameAsync(ulong charUid, GuardianRename rename, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rename);
        var reply = await CallAsync(charUid, InterServerOpcode.IcmdGuardianRename, InterServerOpcode.IcmdGuardianRenameAckOk,
            InterServerOpcode.IcmdGuardianRenameAckCancel, GuardianMessages.EncodeRename(rename), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => EquipStatusUpgradeMessages.DecodeResult(answer.Body),
            { Ok: false } refused => EquipStatusUpgradeResult.Refused(EquipStatusUpgradeMessages.DecodeError(refused.Body)),
            null => EquipStatusUpgradeResult.Refused(EquipStatusUpgradeRules.StoreFailed),
        };
    }

    private async Task<(bool Ok, byte[] Body)?> CallAsync(ulong charUid, InterServerOpcode request, InterServerOpcode ok, InterServerOpcode cancel, byte[] body, CancellationToken ct)
    {
        if (_client() is not { IsConnected: true } client)
        {
            _log($"[guardian] Master not connected; 0x{(ushort)request:X4} for 0x{charUid:X} not sent");
            return null;
        }
        try
        {
            var reply = await client.SendAndAwaitReplyAsync(new InterServerFrame
            {
                Opcode = request,
                Header = new InterServerHeader
                {
                    SourceServerIndex = _selfIndex,
                    DestServerIndex = 0,
                    CharUid = charUid,
                    RequestId = client.AllocateRequestId(),
                },
                Body = body,
            }, new HashSet<InterServerOpcode> { ok, cancel }, Timeout, ct).ConfigureAwait(false);
            return (reply.Opcode == ok, reply.Body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _log($"[guardian] Master did not answer 0x{(ushort)request:X4} for 0x{charUid:X}");
            return null;
        }
    }
}
