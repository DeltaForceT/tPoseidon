using tPoseidon.Core.Game.PvP;

namespace tPoseidon.Core.InterServer;

public sealed class MasterPvp
{
    private readonly MasterChannel _channel;

    public MasterPvp(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _channel = new MasterChannel(client, selfIndex, "pvp", log);
    }

    public async Task<PvpRecord?> LoadLadderAsync(ushort zone, ulong characterId, CancellationToken ct)
    {
        var reply = await _channel.CallAsync(characterId, InterServerOpcode.PvpcmdLadderLoad, InterServerOpcode.PvpcmdLadderLoadAckOk,
            InterServerOpcode.PvpcmdLadderLoadAckCancel, PvpMessages.EncodeLadderRequest(zone, characterId), ct).ConfigureAwait(false);
        return reply is { Ok: true } answer ? PvpMessages.DecodeLadderAck(answer.Body).Record : null;
    }

    public async Task<bool> UpdateMatchAsync(PvpMatchRecord match, PvpParticipantRecord host, PvpParticipantRecord guest, CancellationToken ct)
    {
        var reply = await _channel.CallAsync(host.CharacterId, InterServerOpcode.PvpcmdMatchUpdate, InterServerOpcode.PvpcmdMatchUpdateAckOk,
            InterServerOpcode.PvpcmdMatchUpdateAckCancel, PvpMessages.EncodeMatchUpdate(match, host, guest), ct).ConfigureAwait(false);
        return reply is { Ok: true };
    }

    public async Task<PvpRewardAnswer?> RewardAsync(PvpRewardRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reply = await _channel.CallAsync(request.Header.OwnerId, InterServerOpcode.PvpcmdRewardItem, InterServerOpcode.PvpcmdRewardItemAckOk,
            InterServerOpcode.PvpcmdRewardItemAckCancel, PvpMessages.EncodeRewardRequest(request), ct).ConfigureAwait(false);
        return reply is { } answer ? PvpMessages.DecodeRewardAck(answer.Ok, answer.Body) : null;
    }
}
