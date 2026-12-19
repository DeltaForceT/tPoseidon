using tPoseidon.Core.Data;

namespace tPoseidon.Core.InterServer;

public sealed class MasterPlayerProfile
{
    private readonly MasterChannel _channel;

    public MasterPlayerProfile(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _channel = new MasterChannel(client, selfIndex, "profile", log);
    }

    public async Task<ProfileResult> RunAsync(ulong characterId, ProfileRequest request, CancellationToken ct)
    {
        var reply = await _channel.CallAsync(characterId, InterServerOpcode.TpProfile, InterServerOpcode.TpProfileAckOk,
            InterServerOpcode.TpProfileAckCancel, ProfileMessages.EncodeRequest(request), ct).ConfigureAwait(false);
        return reply switch
        {
            { Ok: true } answer => ProfileMessages.DecodeDone(answer.Body),
            { } answer => ProfileMessages.DecodeRefused(answer.Body),
            _ => ProfileResult.Refused(ProfileError.NoMaster),
        };
    }
}
