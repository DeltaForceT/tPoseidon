using tPoseidon.Core.Data;

namespace tPoseidon.Core.InterServer;

public sealed class MasterMyShopCash : IMyShopCash
{
    private readonly MasterChannel _channel;

    public MasterMyShopCash(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _channel = new MasterChannel(client, selfIndex, "myshop-cash", log);
    }

    public async Task<MyShopCashOutcome> AdjustAsync(ulong charUid, uint accountId, long amount, string reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (amount == 0 || amount is < -CashAdjustMessages.MaxAmount or > CashAdjustMessages.MaxAmount)
        {
            return MyShopCashOutcome.Refused(MyShopCashRefusal.AmountOutOfRange);
        }

        var reply = await _channel.CallAsync(charUid, InterServerOpcode.TpCashAdjust, InterServerOpcode.TpCashAdjustAckOk,
            InterServerOpcode.TpCashAdjustAckCancel, CashAdjustMessages.EncodeRequest(new CashAdjustRequest(accountId, amount, reason)), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => CashAdjustMessages.DecodeDone(answer.Body),
            { } answer => CashAdjustMessages.DecodeRefused(answer.Body),
            _ => MyShopCashOutcome.Refused(MyShopCashRefusal.MasterUnavailable),
        };
    }
}
