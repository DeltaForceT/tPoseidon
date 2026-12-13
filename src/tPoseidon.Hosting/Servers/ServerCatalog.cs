namespace tPoseidon.Hosting.Servers;

public sealed record ServerDefinition(
    string Name,
    HostStr ShortKey,
    HostStr TitleKey,
    string Assembly,
    Func<PortSettings, int> Port,
    Action<PortSettings, int> SetPort,
    TimeSpan ReadyTimeout,
    bool IsShop = false,
    bool StartsWithOthers = false)
{
    public string ShortName => Loc.T(ShortKey);

    public string Title => Loc.T(TitleKey);
}

public static class ServerCatalog
{
    private static readonly TimeSpan ShortStart = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan GameStart = TimeSpan.FromMinutes(5);

    public static IReadOnlyList<ServerDefinition> All { get; } = new[]
    {
        new ServerDefinition("Kr-Lobby", HostStr.HostServerCatalogShortLobby, HostStr.HostServerCatalogLobbyServer, "tPoseidon.Kr2014.LobbyServer", ports => ports.Lobby, (ports, port) => ports.Lobby = port, ShortStart),
        new ServerDefinition("Kr-Master", HostStr.HostServerCatalogShortMaster, HostStr.HostServerCatalogMasterServer, "tPoseidon.Kr2014.MasterServer", ports => ports.Master, (ports, port) => ports.Master = port, ShortStart),
        new ServerDefinition("Kr-Channel", HostStr.HostServerCatalogShortChannel, HostStr.HostServerCatalogChannelServer, "tPoseidon.Kr2014.ChannelServer", ports => ports.Channel, (ports, port) => ports.Channel = port, ShortStart),
        new ServerDefinition("Kr-System", HostStr.HostServerCatalogShortSystem, HostStr.HostServerCatalogSystemServer, "tPoseidon.Kr2014.SystemServer", ports => ports.System, (ports, port) => ports.System = port, ShortStart),
        new ServerDefinition("Kr-Game1", HostStr.HostServerCatalogShortGame1, HostStr.HostServerCatalogGameServer, "tPoseidon.Kr2014.GameServer", ports => ports.Game1, (ports, port) => ports.Game1 = port, GameStart, StartsWithOthers: true),
        new ServerDefinition("Kr-Game2", HostStr.HostServerCatalogShortGame2, HostStr.HostServerCatalogGameServer2, "tPoseidon.Kr2014.GameServer", ports => ports.Game2, (ports, port) => ports.Game2 = port, GameStart, StartsWithOthers: true),
        new ServerDefinition("Kr-Shop", HostStr.HostServerCatalogShortShop, HostStr.HostServerCatalogItemShop, "tPoseidon.WebShop", ports => ports.Shop, (ports, port) => ports.Shop = port, ShortStart, IsShop: true, StartsWithOthers: true),
    };

    public static IEnumerable<ServerDefinition> Enabled(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return All.Where(server => !server.IsShop || settings.ShopEnabled);
    }

    public static IReadOnlyList<int> PlayerFacingPorts(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var ports = new List<int>
        {
            settings.Ports.Lobby,
            settings.Ports.Channel,
            settings.Ports.System,
            settings.Ports.Game1,
            settings.Ports.Game2,
        };
        if (settings.ShopEnabled)
        {
            ports.Add(settings.Ports.Shop);
        }

        return ports;
    }
}
