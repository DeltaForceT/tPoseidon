using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class EnterZoneDoneHandler : IInterServerHandler
{
    private readonly ICharStore _chars;

    public EnterZoneDoneHandler(ICharStore chars)
    {
        _chars = chars ?? throw new ArgumentNullException(nameof(chars));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        var source = frame.Header.SourceServerIndex;
        EnterZoneDone done;
        try
        {
            done = EnterZoneDone.DecodeBody(frame.Body);
        }
        catch (Exception ex) when (ex is InvalidPacketException or ArgumentException or EndOfStreamException)
        {
            ctx.Log($"bad EnterZoneDone body from idx={source}: {ex.Message}");
            await CancelAsync(session, frame, frame.Header.RequestId, frame.Header.CharUid, ct).ConfigureAwait(false);
            return;
        }

        var held = ZoneTransferRules.EnterAllowed(done) ? ctx.Characters.FindOrLoad(done.CharUid, _chars) : null;
        if (held is null)
        {
            ctx.Log($"EnterZoneDone char 0x{done.CharUid:X16} zone {done.ZoneId} refused; sent McmdEnterZoneAckCancel");
            await CancelAsync(session, frame, done.ClientIndex, done.CharUid, ct).ConfigureAwait(false);
            return;
        }

        held.Entered(done.ZoneId, done.StartX, done.StartY);
        if (!_chars.SetCharacterPosition(done.CharUid, done.ZoneId, (ushort)Math.Max((short)0, done.StartX), (ushort)Math.Max((short)0, done.StartY)))
        {
            ctx.Log($"EnterZoneDone char 0x{done.CharUid:X16} zone {done.ZoneId}: the character could not be saved; sent McmdEnterZoneAckCancel");
            await CancelAsync(session, frame, done.ClientIndex, done.CharUid, ct).ConfigureAwait(false);
            return;
        }

        await session.SendAsync(
            ZoneHandoffReplies.Frame(
                InterServerOpcode.McmdEnterZoneAckOk,
                source,
                done.CharUid,
                frame.Header.RequestId,
                new EnterZoneAckOk(done.ClientIndex, done.CharUid, done.Flag).EncodeBody()),
            ct).ConfigureAwait(false);
        ctx.Log($"EnterZoneDone char 0x{done.CharUid:X16} zone {done.ZoneId}; sent McmdEnterZoneAckOk");
    }

    private static ValueTask CancelAsync(MasterServerSession session, InterServerFrame request, ushort clientIndex, ulong charUid, CancellationToken ct) =>
        new(session.SendAsync(
            ZoneHandoffReplies.Frame(
                InterServerOpcode.McmdEnterZoneAckCancel,
                request.Header.SourceServerIndex,
                charUid,
                request.Header.RequestId,
                new ZoneClientRef(clientIndex, charUid).EncodeBody()),
            ct));
}
