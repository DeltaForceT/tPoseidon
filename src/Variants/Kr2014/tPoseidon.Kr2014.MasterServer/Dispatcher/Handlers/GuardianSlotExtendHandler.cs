using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class GuardianSlotExtendHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.IcmdGuardianSlotExtend };

    private readonly IGuardianStateStore _guardians;
    private readonly IEquipStatusUpgradeStore _items;

    public GuardianSlotExtendHandler(IGuardianStateStore guardians, IEquipStatusUpgradeStore items)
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
            (opcode, body) = Extend(charUid, GuardianMessages.DecodeSlotExtend(frame.Body), ctx);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"guardian slot extend char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
            (opcode, body) = (InterServerOpcode.IcmdGuardianSlotExtendAckCancel, EquipStatusUpgradeMessages.EncodeError(EquipStatusUpgradeRules.StoreFailed));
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

    private (InterServerOpcode, byte[]) Extend(ulong charUid, GuardianSlotExtend request, MasterContext ctx)
    {
        if (request.Item.CharacterId != charUid)
        {
            ctx.Log($"guardian slot extend char 0x{charUid:X16}: the item rows belong to another character");
            return (InterServerOpcode.IcmdGuardianSlotExtendAckCancel, EquipStatusUpgradeMessages.EncodeError(EquipStatusUpgradeRules.StoreFailed));
        }
        var stored = _guardians.SetSlotMax(charUid, request.NewSlotMax);
        if (stored != GuardianStateRules.SlotMaxOk)
        {
            ctx.Log($"guardian slot extend char 0x{charUid:X16}: maximum {request.NewSlotMax} refused with code {stored}");
            return (InterServerOpcode.IcmdGuardianSlotExtendAckCancel, EquipStatusUpgradeMessages.EncodeError(stored));
        }
        var taken = _items.Apply(request.Item);
        if (!taken.Succeeded)
        {
            ctx.Log($"guardian slot extend char 0x{charUid:X16}: maximum {request.NewSlotMax} stored, item refused with code {taken.Error}");
            return (InterServerOpcode.IcmdGuardianSlotExtendAckCancel, EquipStatusUpgradeMessages.EncodeError(taken.Error));
        }
        ctx.Log($"guardian slot extend char 0x{charUid:X16}: maximum {request.NewSlotMax}");
        return (InterServerOpcode.IcmdGuardianSlotExtendAckOk, GuardianMessages.EncodeSlotExtendResult(new GuardianSlotExtendResult(taken, request.NewSlotMax)));
    }
}
