using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class GuardianRuneEquipHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.IcmdGuardianRuneStoneEquip };

    private readonly IGuardianStateStore _guardians;
    private readonly IEquipStatusUpgradeStore _items;

    public GuardianRuneEquipHandler(IGuardianStateStore guardians, IEquipStatusUpgradeStore items)
    {
        _guardians = guardians ?? throw new ArgumentNullException(nameof(guardians));
        _items = items ?? throw new ArgumentNullException(nameof(items));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var charUid = frame.Header.CharUid;
        InterServerOpcode opcode;
        byte[] body;
        try
        {
            (opcode, body) = Equip(charUid, GuardianMessages.DecodeRuneEquip(frame.Body), ctx);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"guardian rune char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
            (opcode, body) = (InterServerOpcode.IcmdGuardianRuneStoneEquipAckCancel, EquipStatusUpgradeMessages.EncodeError(EquipStatusUpgradeRules.StoreFailed));
        }
        await session.SendAsync(new InterServerFrame
        {
            Opcode = opcode,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = frame.Header.SourceServerIndex,
                CharUid = charUid,
                RequestId = frame.Header.RequestId,
            },
            Body = body,
        }, ct).ConfigureAwait(false);
    }

    private (InterServerOpcode, byte[]) Equip(ulong charUid, GuardianRuneEquip equip, MasterContext ctx)
    {
        if (equip.Item.CharacterId != charUid || _guardians.Load(charUid, equip.GuardianUid) is null)
        {
            ctx.Log($"guardian rune char 0x{charUid:X16} guardian {equip.GuardianUid}: not the character's guardian");
            return (InterServerOpcode.IcmdGuardianRuneStoneEquipAckCancel, EquipStatusUpgradeMessages.EncodeError(EquipStatusUpgradeRules.StoreFailed));
        }
        if (!_guardians.SetSpecial(equip.GuardianUid, equip.Rune.SkillId, equip.Rune.FType, equip.Rune.Slot))
        {
            ctx.Log($"guardian rune char 0x{charUid:X16} guardian {equip.GuardianUid}: rune {equip.Rune.SkillId} not stored in slot {equip.Rune.Slot}");
            return (InterServerOpcode.IcmdGuardianRuneStoneEquipAckCancel, EquipStatusUpgradeMessages.EncodeError(EquipStatusUpgradeRules.StoreFailed));
        }
        var taken = _items.Apply(equip.Item);
        if (!taken.Succeeded)
        {
            ctx.Log($"guardian rune char 0x{charUid:X16} guardian {equip.GuardianUid}: rune stored, item refused with code {taken.Error}");
            return (InterServerOpcode.IcmdGuardianRuneStoneEquipAckCancel, EquipStatusUpgradeMessages.EncodeError(taken.Error));
        }
        ctx.Log($"guardian rune char 0x{charUid:X16} guardian {equip.GuardianUid}: rune {equip.Rune.SkillId} in slot {equip.Rune.Slot}");
        return (InterServerOpcode.IcmdGuardianRuneStoneEquipAckOk, EquipStatusUpgradeMessages.EncodeResult(taken));
    }
}
