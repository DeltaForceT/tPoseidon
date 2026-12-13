using System.Globalization;
using System.Net;

namespace tPoseidon.Hosting.Servers;

public sealed record PortIssue(IReadOnlyList<string> Servers, string Summary, string Hint);

public static class PortPlan
{
    public const int Lowest = 1024;

    public static PortIssue? Validate(IReadOnlyList<(string Server, string Text)> entries, Func<int, bool> inUse)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(inUse);
        var parsed = new List<(string Server, int Port)>();
        foreach (var (server, text) in entries)
        {
            var trimmed = text.Trim();
            if (!int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < Lowest or > IPEndPoint.MaxPort)
            {
                return new PortIssue(new[] { server }, Loc.F(HostStr.HostPortPlanIsNotAUsablePort, trimmed, server), Loc.F(HostStr.HostPortPlanUseANumberFromTo, Lowest, IPEndPoint.MaxPort));
            }

            parsed.Add((server, port));
        }

        var duplicate = parsed.GroupBy(entry => entry.Port).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            var names = duplicate.Select(entry => entry.Server).ToList();
            return new PortIssue(names, Loc.F(HostStr.HostPortPlanUseTheSamePort, string.Join(" and ", names), duplicate.Key), Loc.T(HostStr.HostPortPlanEveryServerNeedsItsOwn));
        }

        var busy = parsed.FirstOrDefault(entry => inUse(entry.Port));
        if (busy.Server is not null)
        {
            return new PortIssue(new[] { busy.Server }, Loc.F(HostStr.HostPortPlanPortForIsAlreadyUsed, busy.Port, busy.Server), Loc.T(HostStr.HostPortPlanCloseThatProgramOrChoose));
        }

        return null;
    }
}
