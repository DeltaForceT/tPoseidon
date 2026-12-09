using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class JumpUpHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.TpJumpUpStatus, InterServerOpcode.TpJumpUpRecord };

    private readonly IJumpUpStore _store;

    public JumpUpHandler(IJumpUpStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var charUid = frame.Header.CharUid;
        (InterServerOpcode Opcode, byte[] Body) reply;
        try
        {
            reply = frame.Opcode == InterServerOpcode.TpJumpUpStatus
                ? Status(charUid, ctx)
                : Record(charUid, JumpUpMessages.DecodeRecord(frame.Body), ctx);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"jump up 0x{(ushort)frame.Opcode:X4} char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
            reply = (frame.Opcode == InterServerOpcode.TpJumpUpStatus ? InterServerOpcode.TpJumpUpStatusAckCancel : InterServerOpcode.TpJumpUpRecordAckCancel, []);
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

    private (InterServerOpcode, byte[]) Status(ulong charUid, MasterContext ctx)
    {
        var status = _store.StatusOf(charUid);
        ctx.Log($"jump up status char 0x{charUid:X16}: {(status is null ? "no such character" : $"jumped {status.AlreadyJumped}, highest level {status.HighestLevel}")}");
        return status is null
            ? (InterServerOpcode.TpJumpUpStatusAckCancel, [])
            : (InterServerOpcode.TpJumpUpStatusAckOk, JumpUpMessages.EncodeStatus(status));
    }

    private (InterServerOpcode, byte[]) Record(ulong charUid, JumpUpRecordRequest request, MasterContext ctx)
    {
        var recorded = _store.Record(charUid, request.LevelBefore, request.TmLevelBefore);
        ctx.Log($"jump up record char 0x{charUid:X16}: level {request.LevelBefore}, TM level {request.TmLevelBefore} {(recorded ? "recorded" : "refused")}");
        return (recorded ? InterServerOpcode.TpJumpUpRecordAckOk : InterServerOpcode.TpJumpUpRecordAckCancel, []);
    }
}
