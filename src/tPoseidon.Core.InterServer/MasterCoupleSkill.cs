namespace tPoseidon.Core.InterServer;

public sealed class MasterCoupleSkill
{
    private readonly MasterChannel _channel;

    public MasterCoupleSkill(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _channel = new MasterChannel(client, selfIndex, "couple skill", log);
    }

    public async Task<bool> InsertAsync(ulong charUid, CoupleSkillInsert insert, CancellationToken ct)
    {
        var reply = await _channel.CallAsync(charUid, InterServerOpcode.McmdInsertCoupleSkill, InterServerOpcode.McmdInsertCoupleSkillAckOk,
            InterServerOpcode.McmdInsertCoupleSkillAckCancel, CoupleSkillMessages.Encode(insert), ct).ConfigureAwait(false);
        return reply is { Ok: true };
    }
}
