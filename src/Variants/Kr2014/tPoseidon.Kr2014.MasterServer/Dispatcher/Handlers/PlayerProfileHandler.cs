using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class PlayerProfileHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.TpProfile };

    private readonly PlayerProfiler _profiler;

    public PlayerProfileHandler(PlayerProfiler inspector)
    {
        _profiler = inspector ?? throw new ArgumentNullException(nameof(inspector));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var charUid = frame.Header.CharUid;
        ProfileResult result;
        var request = ProfileMessages.DecodeRequest(frame.Body);
        if (request is not { } asked)
        {
            result = ProfileResult.Refused(ProfileError.BadArguments);
        }
        else
        {
            try
            {
                result = _profiler.Run(charUid, asked);
                ctx.Log($"profile char 0x{charUid:X16}: {asked.Op} uid 0x{asked.Uid:X} id {asked.Id} value {asked.Value} extra {asked.Extra} count {asked.Count} -> {(result.Ok ? $"done, value {result.Value}" : result.Error.ToString())}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ctx.Log($"profile char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
                result = ProfileResult.Refused(ProfileError.StoreFailed);
            }
        }

        await session.SendAsync(new InterServerFrame
        {
            Opcode = result.Ok ? InterServerOpcode.TpProfileAckOk : InterServerOpcode.TpProfileAckCancel,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = frame.Header.SourceServerIndex,
                CharUid = charUid,
                RequestId = frame.Header.RequestId,
            },
            Body = result.Ok ? ProfileMessages.EncodeDone(result) : ProfileMessages.EncodeRefused(result.Error),
        }, ct).ConfigureAwait(false);
    }
}
