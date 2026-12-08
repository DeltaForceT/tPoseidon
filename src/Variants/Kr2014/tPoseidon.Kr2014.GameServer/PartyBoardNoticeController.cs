using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Net.Social;

internal sealed class PartyBoardNoticeController : IDisposable
{
    private readonly SystemServerLink _link;
    private readonly Func<ulong, InGameSessionState?> _playerById;
    private readonly Func<InGameSessionState, Opcode, byte[], Task> _sendToViewers;
    private readonly Encoding _text;
    private readonly string _logTag;
    private readonly List<(OfficerOrder Order, DateTimeOffset ReceivedAt)> _pending = [];
    private readonly object _gate = new();

    public PartyBoardNoticeController(
        SystemServerLink link, Func<ulong, InGameSessionState?> playerById,
        Func<InGameSessionState, Opcode, byte[], Task> sendToViewers, Encoding text, string logTag)
    {
        _link = link ?? throw new ArgumentNullException(nameof(link));
        _playerById = playerById ?? throw new ArgumentNullException(nameof(playerById));
        _sendToViewers = sendToViewers ?? throw new ArgumentNullException(nameof(sendToViewers));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
        _link.OrderReceived += OrderAsync;
    }

    public void Dispose() => _link.OrderReceived -= OrderAsync;

    public static readonly TimeSpan PendingLimit = TimeSpan.FromSeconds(30);

    internal int PendingCount
    {
        get
        {
            lock (_gate) return _pending.Count;
        }
    }

    internal async Task OrderAsync(OfficerOrder order, CancellationToken ct)
    {
        if (order.OrderType != PartyBoardFrames.OrderHeadNotice) return;
        if (!PartyBoardFrames.TryReadHeadNoticeOrder(order.Data, _text, out _, out _, out _)) return;
        if (await ApplyAsync(order).ConfigureAwait(false)) return;
        lock (_gate) _pending.Add((order, DateTimeOffset.UtcNow));
    }

    internal async Task RetryPendingAsync(DateTimeOffset now)
    {
        (OfficerOrder Order, DateTimeOffset ReceivedAt)[] waiting;
        lock (_gate) waiting = _pending.ToArray();
        foreach (var entry in waiting)
        {
            if (await ApplyAsync(entry.Order).ConfigureAwait(false))
            {
                lock (_gate) _pending.Remove(entry);
                continue;
            }
            if (now - entry.ReceivedAt <= PendingLimit) continue;
            lock (_gate) _pending.Remove(entry);
            Console.WriteLine($"{_logTag} [party-board] 0x{entry.Order.CharacterId:X} head notice order timed out: the owner never reached this server");
        }
    }

    private async Task<bool> ApplyAsync(OfficerOrder order)
    {
        if (!PartyBoardFrames.TryReadHeadNoticeOrder(order.Data, _text, out var comment, out var kind, out var active)) return true;
        if (_playerById(order.CharacterId) is not { } owner) return false;
        var frames = active
            ? owner.Sign.ShowPartyBoardNotice(owner.PlayerEntityId, kind, comment, _text)
            : owner.Sign.ClearPartyBoardNotice(owner.PlayerEntityId);
        foreach (var frame in frames) await _sendToViewers(owner, (Opcode)frame.Opcode, frame.Payload).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [party-board] 0x{order.CharacterId:X} {(active ? "shows" : "clears")} the recruit notice");
        return true;
    }
}
