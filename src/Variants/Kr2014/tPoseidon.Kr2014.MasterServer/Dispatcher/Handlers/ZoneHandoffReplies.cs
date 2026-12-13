using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

internal static class ZoneHandoffReplies
{
    public static InterServerFrame Frame(InterServerOpcode opcode, ushort destServerIndex, ulong charUid, ushort requestId, byte[] body) => new()
    {
        Opcode = opcode,
        Header = new InterServerHeader
        {
            SourceServerIndex = 0,
            DestServerIndex = destServerIndex,
            CharUid = charUid,
            RequestId = requestId,
        },
        Body = body,
    };

    public static async ValueTask<bool> SendToServerAsync(MasterContext ctx, ushort serverIndex, InterServerFrame frame, CancellationToken ct)
    {
        if (!ctx.Host.TryGetSibling(serverIndex, out var session))
        {
            ctx.Log($"zone handoff 0x{(ushort)frame.Opcode:X4} for char 0x{frame.Header.CharUid:X16}: server idx={serverIndex} is not connected; dropped");
            return false;
        }
        try
        {
            await session.SendAsync(frame, ct).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            ctx.Log($"zone handoff 0x{(ushort)frame.Opcode:X4} for char 0x{frame.Header.CharUid:X16}: sending to idx={serverIndex} failed: {ex.Message}");
            return false;
        }
    }

    public static ValueTask<bool> SendCancelAsync(MasterContext ctx, ushort serverIndex, ushort clientIndex, ulong charUid, CancellationToken ct) =>
        SendToServerAsync(
            ctx,
            serverIndex,
            Frame(InterServerOpcode.McmdLeaveZoneAckCancel, serverIndex, charUid, clientIndex, new ZoneClientRef(clientIndex, charUid).EncodeBody()),
            ct);
}
