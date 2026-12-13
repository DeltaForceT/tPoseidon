using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class PresentBoxHandler : IInterServerHandler
{
    private readonly IItemStore _items;
    private readonly TimeProvider _clock;

    public PresentBoxHandler(IItemStore items, TimeProvider? clock = null)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _clock = clock ?? TimeProvider.System;
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var charUid = frame.Header.CharUid;
        InterServerOpcode opcode;
        byte[] body;
        try
        {
            var (owner, order) = PresentBoxMessages.DecodeRequest(frame.Body);
            var operations = owner == charUid ? PresentBoxTrade.Apply(_items, owner, order, _clock.GetUtcNow()) : null;
            if (operations is null)
            {
                ctx.Log($"present box char 0x{charUid:X16}: box 0x{order.BoxUid:X} refused");
                (opcode, body) = (InterServerOpcode.IcmdUseBonusPresentItemAckCancel, PresentBoxMessages.EncodeDeclined(order.Zone, order.Entity));
            }
            else
            {
                ctx.Log($"present box char 0x{charUid:X16}: box item {order.BoxItemId} opened, {order.Grants.Count} grants");
                (opcode, body) = (InterServerOpcode.IcmdUseBonusPresentItemAckOk, PresentBoxMessages.EncodeAccepted(new PresentBoxResult(order.Zone, order.Entity, operations)));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"present box char 0x{charUid:X16}: {ex.GetType().Name}: {ex.Message}");
            (opcode, body) = (InterServerOpcode.IcmdUseBonusPresentItemAckCancel, PresentBoxMessages.EncodeDeclined(0, 0));
        }
        await session.SendAsync(new InterServerFrame
        {
            Opcode = opcode,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = frame.Header.SourceServerIndex,
                CharUid = charUid,
                RequestId = frame.Header.RequestId,
            },
            Body = body,
        }, ct).ConfigureAwait(false);
    }
}
