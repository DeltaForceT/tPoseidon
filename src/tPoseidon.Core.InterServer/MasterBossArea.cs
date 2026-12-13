using tPoseidon.Core.Game.Monsters;

namespace tPoseidon.Core.InterServer;

public sealed class MasterBossArea
{
    private readonly MasterChannel _channel;

    public MasterBossArea(Func<MasterServerClient?> client, ushort selfIndex, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(client);
        _channel = new MasterChannel(client, selfIndex, "boss area", log);
    }

    public Task AnnounceInfoAsync(BossAreaInfoNotice info, CancellationToken ct) =>
        _channel.SendAsync(0, InterServerOpcode.McmdBossAreaInfo, BossAreaMessages.EncodeInfo(info), ct);

    public Task AnnounceNoticeAsync(BossAreaZoneNotice notice, CancellationToken ct) =>
        _channel.SendAsync(0, InterServerOpcode.McmdBossAreaNotice, BossAreaMessages.EncodeNotice(notice), ct);
}
