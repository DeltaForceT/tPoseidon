using tPoseidon.Core.Data;

namespace tPoseidon.Core.InterServer;

public sealed class MasterPlayerInspect
{
    private readonly MasterChannel _channel;

    public MasterPlayerInspect(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _channel = new MasterChannel(client, selfIndex, "inspect", log);
    }

    public async Task<InspectResult> RunAsync(ulong characterId, InspectRequest request, CancellationToken ct)
    {
        var reply = await _channel.CallAsync(characterId, InterServerOpcode.TpInspect, InterServerOpcode.TpInspectAckOk,
            InterServerOpcode.TpInspectAckCancel, InspectMessages.EncodeRequest(request), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => InspectMessages.DecodeDone(answer.Body),
            { } answer => InspectMessages.DecodeRefused(answer.Body),
            _ => InspectResult.Refused(InspectError.NoMaster),
        };
    }
}
