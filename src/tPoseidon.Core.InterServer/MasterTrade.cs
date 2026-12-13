using tPoseidon.Core.Data;

namespace tPoseidon.Core.InterServer;

public sealed class MasterTrade
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly Func<MasterServerClient?> _client;
    private readonly ushort _selfIndex;
    private readonly IItemStore _items;
    private readonly Action<string> _log;

    public MasterTrade(Func<MasterServerClient?> client, ushort selfIndex, IItemStore items, Action<string> log)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _selfIndex = selfIndex;
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<TradeResult> TradeAsync(TradeOffer first, TradeOffer second, int bagCapacity, CancellationToken ct, byte logType = TradeRules.UserTradeLog)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        var plan = TradePlanner.Plan(first, second, bagCapacity, logType, _items);
        if (plan.Apply is not { } apply) return new TradeResult(plan.Error, null, null);
        var reply = await CallAsync(first.CharacterId, InterServerOpcode.IcmdItemExchange, InterServerOpcode.IcmdItemExchangeAckOk,
            InterServerOpcode.IcmdItemExchangeAckCancel, TradeMessages.EncodeApply(apply), ct).ConfigureAwait(false);
        if (reply is not { Ok: true } answer) return new TradeResult(TradeRules.StoreFailed, null, null);
        var applied = TradeMessages.DecodeApplied(answer.Body);
        return new TradeResult(
            TradeRules.Ok,
            new TradeSideResult(first.CharacterId, apply.FirstMoney.After, Changes(applied.FirstOps)),
            new TradeSideResult(second.CharacterId, apply.SecondMoney.After, Changes(applied.SecondOps)));
    }

    private static List<TradeItemChange> Changes(IReadOnlyList<TradeOp> ops) => ops
        .Select(op => new TradeItemChange(
            op.Kind switch
            {
                TradeOpKind.Update => TradeChangeKind.StackChanged,
                TradeOpKind.Delete => TradeChangeKind.Removed,
                _ => TradeChangeKind.Created,
            },
            op.ItemClass,
            op.ItemIndex,
            op.ItemUid,
            op.Count,
            op.ItemSlot))
        .ToList();

    private async Task<(bool Ok, byte[] Body)?> CallAsync(ulong charUid, InterServerOpcode request, InterServerOpcode ok, InterServerOpcode cancel, byte[] body, CancellationToken ct)
    {
        if (_client() is not { IsConnected: true } client)
        {
            _log($"[trade] Master not connected; 0x{(ushort)request:X4} for 0x{charUid:X} not sent");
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
            _log($"[trade] Master did not answer 0x{(ushort)request:X4} for 0x{charUid:X}");
            return null;
        }
    }
}
