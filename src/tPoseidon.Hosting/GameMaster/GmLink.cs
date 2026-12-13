namespace tPoseidon.Hosting.GameMaster;

public enum GmLinkStatus
{
    NotConnected,
    Connected,
    NotSetUp,
    ServerDown,
    NoGameMaster,
    NotRegistered,
    Refused,
}

public sealed record GmLinkState(GmLinkStatus Status, string Message)
{
    public bool Connected => Status == GmLinkStatus.Connected;
}

public static class GmLink
{
    public static GmLinkState NotConnected => new(GmLinkStatus.NotConnected, Loc.T(HostStr.HostGmLinkNotConnectedEnterYourGm));

    public static async Task<GmLinkState> CheckAsync(IGmToolTransport transport, GmToolEndpoint endpoint, GmLogin login, IGmAccountBook? accounts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(login);
        if (login.Character.Trim().Length == 0)
        {
            return new GmLinkState(GmLinkStatus.NotConnected, Loc.T(HostStr.HostGmLinkEnterTheGmCharacterTo));
        }

        if (login.Password.Length == 0)
        {
            return new GmLinkState(GmLinkStatus.NotConnected, Loc.T(HostStr.HostGmLinkEnterThePasswordOfThe));
        }

        if (transport.IsListening(endpoint) == false)
        {
            return new GmLinkState(GmLinkStatus.ServerDown, Loc.F(HostStr.HostGmLinkTheSystemServerIsNot, endpoint));
        }

        var (registered, listProblem) = accounts is null ? (null, null) : RegisteredNames(accounts);
        if (registered is { Count: 0 })
        {
            return new GmLinkState(GmLinkStatus.NoGameMaster, Loc.T(HostStr.HostGmLinkNoGmCharacterIsRegistered));
        }

        if (registered is not null && !registered.Contains(login.Character.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return new GmLinkState(GmLinkStatus.NotRegistered, Loc.F(HostStr.HostGmLinkIsNotARegisteredGm, login.Character.Trim(), string.Join(", ", registered)));
        }

        if (await transport.LoginAsync(endpoint, login with { Character = login.Character.Trim() }, ct).ConfigureAwait(false))
        {
            return new GmLinkState(GmLinkStatus.Connected, Loc.F(HostStr.HostGmLinkConnectedAsToTheSystem, login.Character.Trim(), endpoint));
        }

        var refused = Loc.F(HostStr.HostGmLinkTheSystemServerOnRefused, endpoint, GmAccounts.LocalPermitIp);
        return new GmLinkState(GmLinkStatus.Refused, listProblem is null ? refused : Loc.F(HostStr.HostGmLinkTheGmListCouldNot, refused, listProblem));
    }

    private static (List<string>? Names, string? Problem) RegisteredNames(IGmAccountBook accounts)
    {
        try
        {
            return (accounts.List().Select(entry => entry.CharacterName).ToList(), null);
        }
        catch (HostingException ex)
        {
            return (null, ex.Message);
        }
    }
}
