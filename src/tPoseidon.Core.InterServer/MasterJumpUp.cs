using tPoseidon.Core.Data;

namespace tPoseidon.Core.InterServer;

public interface IJumpUpMaster
{
    Task<JumpUpStatus?> StatusAsync(ulong charUid, CancellationToken ct);

    Task<bool> RecordAsync(ulong charUid, JumpUpRecordRequest request, CancellationToken ct);
}

public sealed class MasterJumpUp : IJumpUpMaster
{
    private readonly MasterChannel _channel;

    public MasterJumpUp(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        _channel = new MasterChannel(client, selfIndex, "jump-up", log);
    }

    public async Task<JumpUpStatus?> StatusAsync(ulong charUid, CancellationToken ct)
    {
        var reply = await _channel.CallAsync(charUid, InterServerOpcode.TpJumpUpStatus, InterServerOpcode.TpJumpUpStatusAckOk,
            InterServerOpcode.TpJumpUpStatusAckCancel, [], ct).ConfigureAwait(false);
        return reply is { Ok: true } answer ? JumpUpMessages.DecodeStatus(answer.Body) : null;
    }

    public async Task<bool> RecordAsync(ulong charUid, JumpUpRecordRequest request, CancellationToken ct)
    {
        var reply = await _channel.CallAsync(charUid, InterServerOpcode.TpJumpUpRecord, InterServerOpcode.TpJumpUpRecordAckOk,
            InterServerOpcode.TpJumpUpRecordAckCancel, JumpUpMessages.EncodeRecord(request), ct).ConfigureAwait(false);
        return reply is { Ok: true };
    }
}
