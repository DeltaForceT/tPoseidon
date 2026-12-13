using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class BossAreaHandler : IInterServerHandler
{
    public const int FirstZone = 1;
    public const int LastZone = 999;

    public static readonly InterServerOpcode[] Requests =
    {
        InterServerOpcode.McmdBossAreaInfo,
        InterServerOpcode.McmdBossAreaNotice,
    };

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var relays = Relays(
            frame,
            zone => ctx.ResolveGameServer(zone).ServerIndex,
            zone => ctx.ZoneTable is { } table && table.IsEveryServerZone(zone),
            ServerIdentity.GameServers.Select(game => game.ServerIndex).Where(index => ctx.Host.TryGetSibling(index, out _)).ToArray(),
            ctx.Log);
        foreach (var relay in relays)
        {
            if (ctx.Host.TryGetSibling(relay.Header.DestServerIndex, out var target)) await target.SendAsync(relay, ct).ConfigureAwait(false);
        }
    }

    public static IReadOnlyList<InterServerFrame> Relays(
        InterServerFrame frame,
        Func<ushort, ushort> hostOf,
        Func<ushort, bool> onEveryServer,
        IReadOnlyCollection<ushort> connectedServers,
        Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(hostOf);
        ArgumentNullException.ThrowIfNull(onEveryServer);
        ArgumentNullException.ThrowIfNull(connectedServers);
        ArgumentNullException.ThrowIfNull(log);
        var relays = new List<InterServerFrame>();
        if (frame.Opcode == InterServerOpcode.McmdBossAreaInfo)
        {
            if (BossAreaMessages.DecodeInfo(frame.Body) is not { } info)
            {
                log($"boss area info: {frame.Body.Length} B is not a valid request");
                return relays;
            }
            foreach (var relay in BossAreaMessages.InfoRelays(info))
            {
                Add(relays, relay.Zone, InterServerOpcode.McmdBossAreaInfoRelay, BossAreaMessages.EncodeInfoRelay(relay), hostOf, onEveryServer, connectedServers, log);
            }
            return relays;
        }
        if (BossAreaMessages.DecodeNotice(frame.Body) is not { } notice)
        {
            log($"boss area notice: {frame.Body.Length} B is not a valid request");
            return relays;
        }
        foreach (var relay in BossAreaMessages.NoticeRelays(notice))
        {
            Add(relays, relay.Zone, InterServerOpcode.McmdBossAreaNoticeRelay, BossAreaMessages.EncodeNoticeRelay(relay), hostOf, onEveryServer, connectedServers, log);
        }
        return relays;
    }

    private static void Add(
        List<InterServerFrame> relays,
        ushort zone,
        InterServerOpcode opcode,
        byte[] body,
        Func<ushort, ushort> hostOf,
        Func<ushort, bool> onEveryServer,
        IReadOnlyCollection<ushort> connectedServers,
        Action<string> log)
    {
        if (zone < FirstZone || zone > LastZone)
        {
            log($"boss area relay: cannot find zoneId : {zone}");
            return;
        }
        var targets = onEveryServer(zone) ? connectedServers : new[] { hostOf(zone) };
        foreach (var target in targets)
        {
            relays.Add(new InterServerFrame
            {
                Opcode = opcode,
                Header = new InterServerHeader
                {
                    SourceServerIndex = 0,
                    DestServerIndex = target,
                    CharUid = 0,
                    RequestId = 0,
                },
                Body = body,
            });
        }
    }
}
