namespace tPoseidon.Core.InterServer;

public sealed class MasterDrillRank
{
    private readonly MasterChannel _channel;

    public MasterDrillRank(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _channel = new MasterChannel(client, selfIndex, "drill rank", log);
    }

    public Task ReportAsync(ulong charUid, uint depthSum, uint finds, CancellationToken ct) =>
        _channel.SendAsync(charUid, InterServerOpcode.CcmdUpdateDigDrilRankInfo, DrillRankMessages.Encode(charUid, depthSum, finds), ct);
}
