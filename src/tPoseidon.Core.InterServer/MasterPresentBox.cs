using tPoseidon.Core.Net.World;

namespace tPoseidon.Core.InterServer;

public sealed class MasterPresentBox
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly Func<MasterServerClient?> _client;
    private readonly ushort _selfIndex;
    private readonly Action<string> _log;

    public MasterPresentBox(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _selfIndex = selfIndex;
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<PresentBoxResult?> OpenAsync(ulong charUid, PresentBoxOrder order, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (_client() is not { IsConnected: true } client)
        {
            _log($"[presentbox] Master not connected; 0x{(ushort)InterServerOpcode.IcmdUseBonusPresentItem:X4} for 0x{charUid:X} not sent");
            return null;
        }
        try
        {
            var reply = await client.SendAndAwaitReplyAsync(new InterServerFrame
            {
                Opcode = InterServerOpcode.IcmdUseBonusPresentItem,
                Header = new InterServerHeader
                {
                    SourceServerIndex = _selfIndex,
                    DestServerIndex = 0,
                    CharUid = charUid,
                    RequestId = client.AllocateRequestId(),
                },
                Body = PresentBoxMessages.EncodeRequest(charUid, order),
            }, new HashSet<InterServerOpcode> { InterServerOpcode.IcmdUseBonusPresentItemAckOk, InterServerOpcode.IcmdUseBonusPresentItemAckCancel }, Timeout, ct).ConfigureAwait(false);
            return reply.Opcode == InterServerOpcode.IcmdUseBonusPresentItemAckOk ? PresentBoxMessages.DecodeAccepted(reply.Body) : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _log($"[presentbox] Master did not answer 0x{(ushort)InterServerOpcode.IcmdUseBonusPresentItem:X4} for 0x{charUid:X}");
            return null;
        }
    }
}
