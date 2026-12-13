using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class DrillRankHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests =
    {
        InterServerOpcode.CcmdUpdateDigDrilRankInfo,
    };

    private readonly IDrillRankStore _store;

    public DrillRankHandler(IDrillRankStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var (characterId, depthSum, finds) = DrillRankMessages.Decode(frame.Body);
        _store.Report(characterId, (int)Math.Min(depthSum, int.MaxValue), (int)Math.Min(finds, int.MaxValue), DateTimeOffset.UtcNow);
        ctx.Log($"drill rank of 0x{characterId:X16}: depth sum {depthSum}, finds {finds}");
        return ValueTask.CompletedTask;
    }
}
