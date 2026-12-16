using System.Buffers.Binary;

namespace tPoseidon.Hosting;

public static class ClientCountryPortPatch
{
    public const int SiteCount = 2;
    private const int PortAt = 6;

    private static readonly byte?[] ChinesePort = ClientCode.Pattern("C7 86 84 00 00 00 6E 38 00 00 5E C2");

    public static IReadOnlyList<int> FindPending(ReadOnlySpan<byte> executable)
    {
        var sites = new List<int>();
        for (var start = 0; start + ChinesePort.Length <= executable.Length; start++)
        {
            if (ClientCode.MatchesAt(executable, start, ChinesePort))
            {
                sites.Add(start + PortAt);
            }
        }

        return sites.Count == SiteCount ? sites : [];
    }

    public static void Write(Span<byte> executable, IReadOnlyList<int> sites, int lobbyPort)
    {
        ArgumentNullException.ThrowIfNull(sites);
        foreach (var site in sites)
        {
            BinaryPrimitives.WriteInt32LittleEndian(executable.Slice(site, sizeof(int)), lobbyPort);
        }
    }
}
