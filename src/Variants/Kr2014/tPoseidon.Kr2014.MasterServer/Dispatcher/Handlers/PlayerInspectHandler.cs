using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class PlayerInspectHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.TpInspect };

    private readonly PlayerInspector _inspector;

    public PlayerInspectHandler(PlayerInspector inspector)
    {
        _inspector = inspector ?? throw new ArgumentNullException(nameof(inspector));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var charUid = frame.Header.CharUid;
        InspectResult result;
        var request = InspectMessages.DecodeRequest(frame.Body);
        if (request is not { } asked)
        {
            result = InspectResult.Refused(InspectError.BadArguments);
        }
        else
        {
            try
            {
                result = _inspector.Run(charUid, asked);
                ctx.Log($"inspect char 0x{charUid:X16}: {asked.Op} {asked.Place} item 0x{asked.ItemUid:X} index {asked.ItemIndex} count {asked.Count} amount {asked.Amount} -> {(result.Ok ? $"done, value {result.Value}" : result.Error.ToString())}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ctx.Log($"inspect char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
                result = InspectResult.Refused(InspectError.StoreFailed);
            }
        }

        await session.SendAsync(new InterServerFrame
        {
            Opcode = result.Ok ? InterServerOpcode.TpInspectAckOk : InterServerOpcode.TpInspectAckCancel,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = frame.Header.SourceServerIndex,
                CharUid = charUid,
                RequestId = frame.Header.RequestId,
            },
            Body = result.Ok ? InspectMessages.EncodeDone(result) : InspectMessages.EncodeRefused(result.Error),
        }, ct).ConfigureAwait(false);
    }
}
