using tPoseidon.Core.Common;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class PrepareEnteringZoneAckHandler : IInterServerHandler
{
    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        if (frame.Opcode == InterServerOpcode.McmdPrepareEnteringZoneAckCancel)
        {
            await HandleCancelAsync(frame, ctx, ct).ConfigureAwait(false);
            return;
        }

        PrepareEnteringZoneAck ack;
        try
        {
            ack = PrepareEnteringZoneAck.DecodeBody(frame.Body);
        }
        catch (Exception ex) when (ex is InvalidPacketException or ArgumentException or EndOfStreamException)
        {
            ctx.Log($"bad PrepareEnteringZone answer from idx={frame.Header.SourceServerIndex}: {ex.Message}");
            return;
        }

        var held = ctx.Characters.Find(ack.CharUid);
        var pending = held?.TakeTransfer(ack.Ticket);
        if (pending is null || pending.ToZone != ack.ToZone)
        {
            ctx.Log($"PrepareEnteringZone answer for char 0x{ack.CharUid:X16} ticket 0x{ack.Ticket:X4} matches no transfer the Master started; sent McmdLeaveZoneAckCancel");
            await ZoneHandoffReplies.SendCancelAsync(ctx, ack.SourceServerIndex, ack.ClientIndex, ack.CharUid, ct).ConfigureAwait(false);
            return;
        }

        var port = ServerIdentity.GameServers.First(s => s.ServerIndex == pending.DestServerIndex).GameListenPort;
        var url = ServerEndpointConfig.PublicIp;
        var leaveAck = new LeaveZoneAck
        {
            ClientIndex = ack.ClientIndex,
            CharUid = ack.CharUid,
            ServerUrl = url,
            ServerPort = port,
            ClientUrl = url,
            ClientPort = port,
            Ticket = ack.Ticket,
            ToZone = ack.ToZone,
            StartX = ack.StartX,
            StartY = ack.StartY,
            ChangeType = ack.ChangeType,
        };
        await ZoneHandoffReplies.SendToServerAsync(
            ctx,
            ack.SourceServerIndex,
            ZoneHandoffReplies.Frame(InterServerOpcode.McmdLeaveZoneAckOk, ack.SourceServerIndex, ack.CharUid, ack.ClientIndex, leaveAck.EncodeBody()),
            ct).ConfigureAwait(false);
        ctx.Log($"PrepareEnteringZone answered for char 0x{ack.CharUid:X16}; sent McmdLeaveZoneAckOk to idx={ack.SourceServerIndex} (port {port}, ticket 0x{ack.Ticket:X4})");
    }

    private static async ValueTask HandleCancelAsync(InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        PrepareEnteringZoneCancel cancel;
        try
        {
            cancel = PrepareEnteringZoneCancel.DecodeBody(frame.Body);
        }
        catch (Exception ex) when (ex is InvalidPacketException or ArgumentException or EndOfStreamException)
        {
            ctx.Log($"bad PrepareEnteringZone cancel from idx={frame.Header.SourceServerIndex}: {ex.Message}");
            return;
        }

        ctx.Characters.Find(cancel.CharUid)?.CancelTransfer();
        ctx.Log($"PrepareEnteringZone refused by idx={frame.Header.SourceServerIndex} for char 0x{cancel.CharUid:X16}; sent McmdLeaveZoneAckCancel");
        await ZoneHandoffReplies.SendCancelAsync(ctx, cancel.SourceServerIndex, cancel.ClientIndex, cancel.CharUid, ct).ConfigureAwait(false);
    }
}
