namespace tPoseidon.Hosting.ClientScan;

public sealed class ClientAddressCheck : IClientCheck
{
    public const string CheckId = "address";

    public string Id => CheckId;

    public bool ReadsWorldData => false;

    public IReadOnlyList<ScanFinding> Run(ClientScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.ExecutablePath is not { } executable)
        {
            return [];
        }

        var bytes = File.ReadAllBytes(executable);
        var offsets = ClientAddressPatch.Slots.Select(lobby => ClientAddressPatch.FindSlot(bytes, lobby)).ToList();
        if (offsets.Any(offset => offset < 0))
        {
            return [];
        }

        var findings = new List<ScanFinding>();
        if (context.LobbyPort != 0 && context.LobbyPort != ClientAddressPatch.ClientLobbyPort)
        {
            findings.Add(ScanFinding.Problem(Id, Loc.F(HostStr.HostClientAddressCheckTheKrClientAlwaysConnects, ClientAddressPatch.ClientLobbyPort, context.LobbyPort)));
        }

        var current = offsets.Select(offset => ClientAddressPatch.ReadAddress(bytes, offset)).Distinct(StringComparer.Ordinal).ToList();
        var shown = string.Join(" and ", current);
        if (context.ServerAddress is null)
        {
            findings.Add(ScanFinding.Pass(Id, Loc.F(HostStr.HostClientAddressCheckTheClientConnectsToPlay, shown)));
            return findings;
        }

        string target;
        try
        {
            target = ClientAddressPatch.ClientAddressFor(context.ServerAddress);
        }
        catch (HostingException ex)
        {
            findings.Add(ScanFinding.Warning(Id, ex.Message));
            return findings;
        }

        var shopUrl = context.ShopPort > 0 ? KrShopAddressPatch.BaseUrl(target, context.ShopPort) : null;
        var shopCurrent = KrShopAddressPatch.PatchedBaseUrl(bytes);
        if (current.Count == 1 && string.Equals(current[0], target, StringComparison.Ordinal) && shopUrl is not null && !string.Equals(shopCurrent, shopUrl, StringComparison.Ordinal))
        {
            findings.Add(ScanFinding.Warning(Id, Loc.F(HostStr.HostClientAddressCheckTheClientConnectsToBut, target, shopUrl), AddressPatchFix.FixId));
            return findings;
        }

        findings.Add(current.Count == 1 && string.Equals(current[0], target, StringComparison.Ordinal)
            ? ScanFinding.Pass(Id, Loc.F(HostStr.HostAddressPatchFixTheClientAlreadyConnectsTo, target))
            : ScanFinding.Warning(Id, Loc.F(HostStr.HostClientAddressCheckTheClientConnectsToBut2, shown, target), AddressPatchFix.FixId));
        return findings;
    }
}
