using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class GuardianGiveHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.TpGuardianGive, InterServerOpcode.TpGuardianRemove };

    private readonly IGuardianGiftStore _store;

    public GuardianGiveHandler(IGuardianGiftStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var charUid = frame.Header.CharUid;
        var removing = frame.Opcode == InterServerOpcode.TpGuardianRemove;
        (InterServerOpcode Opcode, byte[] Body) reply;
        try
        {
            reply = removing ? Remove(charUid, frame, ctx) : Give(charUid, frame, ctx);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"guardian {(removing ? "remove" : "give")} char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
            reply = (removing ? InterServerOpcode.TpGuardianRemoveAckCancel : InterServerOpcode.TpGuardianGiveAckCancel, []);
        }
        await session.SendAsync(new InterServerFrame
        {
            Opcode = reply.Opcode,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = frame.Header.SourceServerIndex,
                CharUid = charUid,
                RequestId = frame.Header.RequestId,
            },
            Body = reply.Body,
        }, ct).ConfigureAwait(false);
    }

    private (InterServerOpcode Opcode, byte[] Body) Give(ulong charUid, InterServerFrame frame, MasterContext ctx)
    {
        var gift = GuardianGiftMessages.DecodeGift(charUid, frame.Body);
        var result = _store.Give(gift);
        ctx.Log($"guardian give char 0x{charUid:X16} type {gift.GuardianType} rare {gift.RareType}: {result.Error}{(result.Succeeded ? $" guardian {result.GuardianUid} slot {result.SlotNum}" : string.Empty)}");
        return (InterServerOpcode.TpGuardianGiveAckOk, GuardianGiftMessages.EncodeResult(result));
    }

    private (InterServerOpcode Opcode, byte[] Body) Remove(ulong charUid, InterServerFrame frame, MasterContext ctx)
    {
        var (slotNum, summonSkillId) = GuardianGiftMessages.DecodeRemove(frame.Body);
        var removal = _store.Remove(charUid, slotNum, summonSkillId);
        ctx.Log($"guardian remove char 0x{charUid:X16} slot {slotNum}: {removal.Error}{(removal.Succeeded ? $" guardian {removal.GuardianUid}" : string.Empty)}");
        return (InterServerOpcode.TpGuardianRemoveAckOk, GuardianGiftMessages.EncodeRemoval(removal));
    }
}
