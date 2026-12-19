using System.Text;
using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record CashAdjustRequest(uint AccountId, long Amount, string Reason);

public static class CashAdjustMessages
{
    public const long MaxAmount = 1_000_000_000;

    public const int MaxReasonBytes = 100;

    public static byte[] EncodeRequest(CashAdjustRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reason = Encoding.UTF8.GetBytes(request.Reason.Length > MaxReasonBytes ? request.Reason[..MaxReasonBytes] : request.Reason);
        var w = new PacketWriter(14 + reason.Length);
        w.WriteUInt32(request.AccountId);
        w.WriteInt64(request.Amount);
        w.WriteUInt16((ushort)reason.Length);
        w.WriteBytes(reason);
        return w.ToArray();
    }

    public static CashAdjustRequest DecodeRequest(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var account = r.ReadUInt32();
        var amount = r.ReadInt64();
        var length = r.ReadUInt16();
        var reason = Encoding.UTF8.GetString(r.ReadBytes(length));
        return new CashAdjustRequest(account, amount, reason);
    }

    public static byte[] EncodeDone(long balance, long applied)
    {
        var w = new PacketWriter(16);
        w.WriteInt64(balance);
        w.WriteInt64(applied);
        return w.ToArray();
    }

    public static MyShopCashOutcome DecodeDone(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var balance = r.ReadInt64();
        var applied = r.ReadInt64();
        return new MyShopCashOutcome(true, balance, applied, MyShopCashRefusal.None);
    }

    public static byte[] EncodeRefused(MyShopCashRefusal refusal) => [(byte)refusal];

    public static MyShopCashOutcome DecodeRefused(ReadOnlySpan<byte> body) =>
        MyShopCashOutcome.Refused(body.Length > 0 && Enum.IsDefined((MyShopCashRefusal)body[0]) ? (MyShopCashRefusal)body[0] : MyShopCashRefusal.StoreFailed);
}
