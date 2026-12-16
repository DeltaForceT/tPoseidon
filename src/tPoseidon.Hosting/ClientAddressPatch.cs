using System.Net;
using System.Net.Sockets;
using System.Text;

namespace tPoseidon.Hosting;

public sealed record ClientAddressResult(string Address, bool Changed, string? BackupPath);

public sealed record ClientLobbySlot(string Service, string PrecedingAddress, string BuiltInAddress, string? LeadingAddress = null);

public static class ClientAddressPatch
{
    public const int SlotBytes = 16;
    public const int ClientLobbyPort = 9980;
    public const string BackupSuffix = ".tposeidon-original";

    public static IReadOnlyList<ClientLobbySlot> Slots { get; } = new[]
    {
        new ClientLobbySlot(ClientFolder.KoreanService, "192.168.12.221", "211.44.251.24"),
        new ClientLobbySlot(ClientFolder.EnglishService, "192.168.12.26", "216.39.108.160"),
    };

    public static IReadOnlyList<ClientLobbySlot> CountrySlots { get; } = new[]
    {
        new ClientLobbySlot("japanese", "192.168.12.77", "124.39.123.69", "221.246.251.117"),
        new ClientLobbySlot("chinese", "192.168.12.206", "61.152.107.140", "61.152.107.206"),
    };

    public static int FindSlot(ReadOnlySpan<byte> executable, ClientLobbySlot lobby)
    {
        ArgumentNullException.ThrowIfNull(lobby);
        var marker = Encoding.ASCII.GetBytes(lobby.PrecedingAddress + "\0");
        var first = executable.IndexOf(marker);
        if (first < 0 || executable[(first + marker.Length)..].IndexOf(marker) >= 0 || first % SlotBytes != 0 || first + 2 * SlotBytes > executable.Length)
        {
            return -1;
        }

        var slot = first + SlotBytes;
        var text = executable.Slice(slot, SlotBytes);
        var end = text.IndexOf((byte)0);
        if (end <= 0 || !IsIpv4(Encoding.ASCII.GetString(text[..end])) || text[end..].IndexOfAnyExcept((byte)0) >= 0)
        {
            return -1;
        }

        return slot;
    }

    public static int FindLeadingSlot(ReadOnlySpan<byte> executable, ClientLobbySlot lobby)
    {
        ArgumentNullException.ThrowIfNull(lobby);
        var slot = FindSlot(executable, lobby);
        if (slot < SlotBytes * 2 || lobby.LeadingAddress is null)
        {
            return -1;
        }

        var leading = slot - 2 * SlotBytes;
        var text = executable.Slice(leading, SlotBytes);
        var end = text.IndexOf((byte)0);
        return end > 0 && IsIpv4(Encoding.ASCII.GetString(text[..end])) && text[end..].IndexOfAnyExcept((byte)0) < 0 ? leading : -1;
    }

    public static string ReadAddress(ReadOnlySpan<byte> executable, int slot)
    {
        var text = executable.Slice(slot, SlotBytes);
        return Encoding.ASCII.GetString(text[..text.IndexOf((byte)0)]);
    }

    public static void WriteAddress(Span<byte> executable, int slot, string address)
    {
        var bytes = Encoding.ASCII.GetBytes(address);
        if (!IsIpv4(address) || bytes.Length >= SlotBytes)
        {
            throw new ArgumentException($"{address} is not an IPv4 address.", nameof(address));
        }

        var target = executable.Slice(slot, SlotBytes);
        target.Clear();
        bytes.CopyTo(target);
    }

    public static string ClientAddressFor(string serverAddress)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverAddress);
        var trimmed = serverAddress.Trim();
        if (IPAddress.TryParse(trimmed, out var parsed))
        {
            return parsed.AddressFamily == AddressFamily.InterNetwork
                ? parsed.ToString()
                : throw new HostingException(Loc.F(HostStr.HostClientAddressPatchTheKrClientOnlyConnects, trimmed), Loc.T(HostStr.HostClientAddressPatchUseTheServerSIpv4), null);
        }

        IPAddress[] found;
        try
        {
            found = Dns.GetHostAddresses(trimmed);
        }
        catch (SocketException ex)
        {
            throw new HostingException(Loc.F(HostStr.HostClientAddressPatchCouldNotLookUp, trimmed, ex.Message), Loc.T(HostStr.HostClientAddressPatchCheckTheServerAddressOr), ex);
        }

        return found.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork)?.ToString()
            ?? throw new HostingException(Loc.F(HostStr.HostClientAddressPatchHasNoIpv4AddressAnd, trimmed), Loc.T(HostStr.HostClientAddressPatchUseTheServerSIpv4), null);
    }

    public static ClientAddressResult Apply(string executablePath, string serverAddress, int lobbyPort, int shopPort = 0, int storageWeightLimit = ClientStorageWeightPatch.OriginalFormula)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (lobbyPort != ClientLobbyPort)
        {
            throw new HostingException(
                Loc.F(HostStr.HostClientAddressPatchTheKrClientAlwaysConnects, ClientLobbyPort, lobbyPort),
                Loc.F(HostStr.HostClientAddressPatchSetTheLobbyPortBack, ClientLobbyPort),
                null);
        }

        var address = ClientAddressFor(serverAddress);
        var bytes = File.ReadAllBytes(executablePath);
        var slots = Slots.Select(lobby => FindSlot(bytes, lobby)).ToArray();
        if (slots.Any(slot => slot < 0))
        {
            throw new PlayFailure(
                PlayFailureReason.NotKr2014Client,
                Loc.F(HostStr.HostClientAddressPatchIsNotTheKrClient, Path.GetFileName(executablePath)),
                Loc.T(HostStr.HostClientAddressPatchUseTheKrClientOr),
                null);
        }

        var countrySlots = CountrySlots
            .SelectMany(lobby => new[] { FindSlot(bytes, lobby), FindLeadingSlot(bytes, lobby) })
            .Where(slot => slot >= 0)
            .ToArray();
        var shopUrl = shopPort > 0 ? KrShopAddressPatch.BaseUrl(address, shopPort) : null;
        var shopPending = shopUrl is not null && !string.Equals(KrShopAddressPatch.PatchedBaseUrl(bytes), shopUrl, StringComparison.Ordinal);
        var imeSite = ClientImePatch.FindUnpatched(bytes);
        var minimapPlan = ClientMinimapPatch.FindUnpatched(bytes);
        var tooltipPlan = ClientTooltipPatch.FindUnpatched(bytes);
        var gmIconSite = ClientGmMailIconPatch.FindUnpatched(bytes);
        var storageWeightSite = ClientStorageWeightPatch.FindPending(bytes, storageWeightLimit);
        var countryPortSites = ClientCountryPortPatch.FindPending(bytes);
        var textPlan = ClientTextPatch.FindUnpatched(bytes);
        if (!shopPending && imeSite < 0 && minimapPlan is null && tooltipPlan is null && gmIconSite < 0 && storageWeightSite < 0 && countryPortSites.Count == 0 && textPlan is null && slots.Concat(countrySlots).All(slot => string.Equals(ReadAddress(bytes, slot), address, StringComparison.Ordinal)))
        {
            return new ClientAddressResult(address, false, null);
        }

        string? backup = null;
        var backupPath = executablePath + BackupSuffix;
        try
        {
            if (!File.Exists(backupPath))
            {
                File.Copy(executablePath, backupPath);
                backup = backupPath;
            }

            foreach (var slot in slots.Concat(countrySlots))
            {
                WriteAddress(bytes, slot, address);
            }

            if (shopPending)
            {
                var shopResult = KrShopAddressPatch.Apply(bytes, shopUrl!);
                if (!shopResult.Succeeded)
                {
                    throw new PlayFailure(PlayFailureReason.NotKr2014Client, shopResult.Message, Loc.T(HostStr.HostClientAddressPatchUseTheKrClientOr), null);
                }
            }

            if (imeSite >= 0)
            {
                ClientImePatch.Write(bytes, imeSite);
            }

            if (minimapPlan is not null)
            {
                ClientMinimapPatch.Write(bytes, minimapPlan);
            }

            if (tooltipPlan is not null)
            {
                ClientTooltipPatch.Write(bytes, tooltipPlan);
            }

            if (gmIconSite >= 0)
            {
                ClientGmMailIconPatch.Write(bytes, gmIconSite);
            }

            if (storageWeightSite >= 0)
            {
                ClientStorageWeightPatch.Write(bytes, storageWeightSite, storageWeightLimit);
            }

            if (countryPortSites.Count > 0)
            {
                ClientCountryPortPatch.Write(bytes, countryPortSites, lobbyPort);
            }

            if (textPlan is not null)
            {
                ClientTextPatch.Write(bytes, textPlan);
            }

            File.WriteAllBytes(executablePath, bytes);
        }
        catch (IOException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientRunning, Loc.F(HostStr.HostClientAddressPatchCouldNotUpdate, executablePath, ex.Message), Loc.T(HostStr.HostClientAddressPatchCloseTheGameClientThen), ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientNotWritable, Loc.F(HostStr.HostClientAddressPatchCouldNotUpdate, executablePath, ex.Message), Loc.T(HostStr.HostClientFolderMoveTheClientToA), ex);
        }

        return new ClientAddressResult(address, true, backup);
    }

    private static bool IsIpv4(string text) =>
        IPAddress.TryParse(text, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork && parsed.ToString() == text;
}
