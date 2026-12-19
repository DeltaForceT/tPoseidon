using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class CashAdjustHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.TpCashAdjust };

    private readonly ICashShopStore _store;
    private readonly CashShopPolicy _policy;

    public CashAdjustHandler(ICashShopStore store, CashShopPolicy policy)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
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
            reply = Adjust(charUid, CashAdjustMessages.DecodeRequest(frame.Body), ctx);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"my shop cash char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
            reply = (InterServerOpcode.TpCashAdjustAckCancel, CashAdjustMessages.EncodeRefused(MyShopCashRefusal.StoreFailed));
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

    private (InterServerOpcode, byte[]) Adjust(ulong charUid, CashAdjustRequest request, MasterContext ctx)
    {
        if (_policy.Mode != CashMode.Balance)
        {
            ctx.Log($"my shop cash char 0x{charUid:X16}: refused, the item shop of this server is {_policy.Mode} and keeps no balance");
            return (InterServerOpcode.TpCashAdjustAckCancel, CashAdjustMessages.EncodeRefused(MyShopCashRefusal.NotKeptAsBalance));
        }

        if (request.Amount == 0 || request.Amount is < -CashAdjustMessages.MaxAmount or > CashAdjustMessages.MaxAmount)
        {
            return (InterServerOpcode.TpCashAdjustAckCancel, CashAdjustMessages.EncodeRefused(MyShopCashRefusal.AmountOutOfRange));
        }

        var before = _store.Balance(request.AccountId, _policy.StartingBalance);
        var after = _store.Grant(request.AccountId, request.Amount, _policy.StartingBalance, request.Reason);
        ctx.Log($"my shop cash char 0x{charUid:X16} account {request.AccountId}: {request.Amount:+#;-#;0} asked, balance {before} -> {after} ({request.Reason})");
        return (InterServerOpcode.TpCashAdjustAckOk, CashAdjustMessages.EncodeDone(after, after - before));
    }
}
