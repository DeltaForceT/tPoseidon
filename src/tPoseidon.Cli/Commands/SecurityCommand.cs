using System.Globalization;
using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Security;

namespace tPoseidon.Cli.Commands;

internal static class SecurityCommand
{
    private static (string Key, string Label)[] CounterLabels =>
    [
        ("accepted", "accepted"),
        ("refusedBanned", Loc.T(CliStr.CliSecurityCommandRefusedBanned)),
        ("refusedAddressRate", Loc.T(CliStr.CliSecurityCommandRefusedConnectionRate)),
        ("refusedAddressLimit", Loc.T(CliStr.CliSecurityCommandRefusedConnectionsPerAddress)),
        ("refusedServerFull", Loc.T(CliStr.CliSecurityCommandRefusedServerFull)),
        ("refusedTooManyPending", Loc.T(CliStr.CliSecurityCommandRefusedTooManyLoggingIn)),
        ("handshakeTimeouts", Loc.T(CliStr.CliSecurityCommandClosedNoValidFrame)),
        ("loginTimeouts", Loc.T(CliStr.CliSecurityCommandClosedNoLogin)),
        ("idleTimeouts", Loc.T(CliStr.CliSecurityCommandClosedIdle)),
        ("partialFrames", Loc.T(CliStr.CliSecurityCommandClosedPartialFrame)),
        ("oversizedFrames", Loc.T(CliStr.CliSecurityCommandClosedOversizedFrame)),
        ("malformedFrames", Loc.T(CliStr.CliSecurityCommandClosedMalformedFrame)),
        ("packetFloods", Loc.T(CliStr.CliSecurityCommandClosedPacketFlood)),
        ("loginFailures", Loc.T(CliStr.CliSecurityCommandFailedLogins)),
        ("lockouts", Loc.T(CliStr.CliSecurityCommandLoginLockouts)),
        ("lockedOutAttempts", Loc.T(CliStr.CliSecurityCommandLoginsRefusedWhileLockedOut)),
        ("bans", "auto-bans"),
        ("banKicks", Loc.T(CliStr.CliSecurityCommandSessionsClosedByBans)),
        ("requestsRefused", Loc.T(CliStr.CliSecurityCommandWebRequestsRefused)),
    ];

    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        var action = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : "status";
        var target = commandLine.Positionals.Count > 1 ? commandLine.Positionals[1] : null;
        if (commandLine.Positionals.Count > 2)
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandUnexpectedArgument, commandLine.Positionals[2]));
        }

        return action switch
        {
            "status" => Status(paths, commandLine, target),
            "ban" => Ban(paths, commandLine, Required(target, "ban")),
            "unban" => Unban(paths, commandLine, Required(target, "unban")),
            "allow" => Allow(paths, commandLine, Required(target, "allow")),
            "disallow" => Disallow(paths, commandLine, Required(target, "disallow")),
            _ => throw new CliException(Loc.F(CliStr.CliSecurityCommandUnknownSecurityCommandRunTposeidon, action)),
        };
    }

    public static int Help()
    {
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandTposeidonSecurityStatusBanUnban));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandTheConnectionGuardInEvery));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandBansAddressesThatKeepBreaking));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliGmCommandCommands));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandStatusWhatEachServerS));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandBanAddressRangeBlockAn));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandMinutesNForNMinutes));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandReasonTextANoteKept));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandUnbanAddressRangeLiftA));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandAllowAddressRangeAlwaysAllow));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandReasonText));
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandDisallowAddressRangeTakeAn));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandLoopbackAndTheSecurityTrustedaddress));
        return 0;
    }

    private static string Required(string? target, string action) =>
        string.IsNullOrWhiteSpace(target)
            ? throw new CliException(Loc.F(CliStr.CliSecurityCommandSayWhichAddressTposeidonSecurity, action))
            : target.Trim();

    private static int Status(InstallPaths paths, CommandLine commandLine, string? target)
    {
        commandLine.RejectUnknown();
        if (target is not null)
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandUnexpectedArgument, target));
        }

        var now = DateTimeOffset.UtcNow;
        var overview = SecurityState.Read(paths, now);
        Console.WriteLine(Loc.F(CliStr.CliSecurityCommandConnectionGuardStatus, overview.Folder));
        Console.WriteLine();
        if (overview.Servers.Count == 0)
        {
            Console.WriteLine(Loc.T(CliStr.CliSecurityCommandNoServerHasReportedYet));
        }

        foreach (var server in overview.Servers)
        {
            var snapshot = server.Snapshot;
            var state = server.Running
                ? Loc.F(CliStr.CliSecurityCommandConnectionsLoggingInTrusted, snapshot.Connections, snapshot.Pending, snapshot.TrustedConnections)
                : Loc.F(CliStr.CliSecurityCommandNotRunningLastReport, Local(snapshot.UpdatedAt));
            Console.WriteLine($"  {snapshot.Server,-12} {state}");
            var counts = CounterLabels
                .Where(label => snapshot.Counters.TryGetValue(label.Key, out var value) && value > 0 && label.Key != "accepted")
                .Select(label => string.Create(CultureInfo.InvariantCulture, $"{label.Label} {snapshot.Counters[label.Key]}"))
                .ToList();
            var accepted = snapshot.Counters.GetValueOrDefault("accepted");
            Console.WriteLine(Loc.F(CliStr.CliSecurityCommandAccepted, "", accepted, (counts.Count > 0 ? "; " + string.Join("; ", counts) : Loc.T(CliStr.CliSecurityCommandNothingRefusedOrClosed))));
        }

        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandBlockedAddresses));
        if (overview.Blocked.Count == 0)
        {
            Console.WriteLine(Loc.T(CliStr.CliSecurityCommandNone));
        }

        foreach (var blocked in overview.Blocked.OrderBy(b => b.Until ?? DateTimeOffset.MaxValue))
        {
            var until = blocked.Until is { } end ? Loc.F(CliStr.CliSecurityCommandUntil, Local(end)) : Loc.T(CliStr.CliSecurityCommandUntilUnbanned);
            var source = blocked.Manual ? "manual" : Loc.F(CliStr.CliSecurityCommandAuto, string.Join(", ", blocked.Servers));
            var reason = string.IsNullOrWhiteSpace(blocked.Reason) ? "" : $" - {blocked.Reason}";
            Console.WriteLine($"  {blocked.Address,-20} {until,-27} {source}{reason}");
        }

        Console.WriteLine();
        Console.WriteLine(Loc.F(CliStr.CliSecurityCommandAlwaysAllowedLoopback, string.Concat(overview.Trusted.Select(text => Loc.F(CliStr.CliSecurityCommandSettings, text))), string.Concat(overview.Allowed.Select(entry => ", " + entry.Address))));

        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSecurityCommandRecentIncidents));
        if (overview.Incidents.Count == 0)
        {
            Console.WriteLine(Loc.T(CliStr.CliSecurityCommandNone));
        }

        foreach (var incident in overview.Incidents.Take(15))
        {
            Console.WriteLine($"  {Local(incident.At)}  {incident.Server,-10} {incident.Address,-16} {incident.Kind}: {incident.Detail}");
        }

        return 0;
    }

    private static int Ban(InstallPaths paths, CommandLine commandLine, string target)
    {
        commandLine.RejectUnknown("minutes", "reason");
        TimeSpan? length = null;
        if (commandLine.Option("minutes") is { } minutesText)
        {
            length = int.TryParse(minutesText, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes > 0
                ? TimeSpan.FromMinutes(minutes)
                : throw new CliException(Loc.F(CliStr.CliSecurityCommandIsNotANumberOf, minutesText));
        }

        var ban = SecurityState.Ban(paths, target, length, commandLine.Option("reason") ?? "", DateTimeOffset.UtcNow);
        Console.WriteLine(Loc.F(CliStr.CliSecurityCommandBannedRunningServersCloseIts, ban.Address, (ban.Until is { } until ? Loc.F(CliStr.CliSecurityCommandUntil, Local(until)) : Loc.T(CliStr.CliSecurityCommandUntilYouUnbanIt))));
        return 0;
    }

    private static int Unban(InstallPaths paths, CommandLine commandLine, string target)
    {
        commandLine.RejectUnknown();
        var result = SecurityState.Unban(paths, target, DateTimeOffset.UtcNow);
        var parts = new List<string>();
        if (result.ManualRemoved > 0)
        {
            parts.Add(Loc.T(CliStr.CliSecurityCommandRemovedTheManualBan));
        }

        if (result.AutoLifted > 0)
        {
            parts.Add(Loc.T(CliStr.CliSecurityCommandLiftedTheAutomaticBan));
        }

        Console.WriteLine(parts.Count == 0
            ? Loc.F(CliStr.CliSecurityCommandWasNotBannedItsStrikes, SecurityState.Parse(target))
            : Loc.F(CliStr.CliSecurityCommandRunningServersPickThisUp, SecurityState.Parse(target), string.Join(" and ", parts)));
        return 0;
    }

    private static int Allow(InstallPaths paths, CommandLine commandLine, string target)
    {
        commandLine.RejectUnknown("reason");
        var added = SecurityState.Allow(paths, target, commandLine.Option("reason") ?? "", DateTimeOffset.UtcNow);
        Console.WriteLine(added
            ? Loc.F(CliStr.CliSecurityCommandIsNowAlwaysAllowed, SecurityState.Parse(target))
            : Loc.F(CliStr.CliSecurityCommandWasAlreadyOnTheAllow, SecurityState.Parse(target)));
        return 0;
    }

    private static int Disallow(InstallPaths paths, CommandLine commandLine, string target)
    {
        commandLine.RejectUnknown();
        var removed = SecurityState.Disallow(paths, target);
        Console.WriteLine(removed > 0
            ? Loc.F(CliStr.CliSecurityCommandIsOffTheAllowList, SecurityState.Parse(target))
            : Loc.F(CliStr.CliSecurityCommandWasNotOnTheAllow, SecurityState.Parse(target)));
        return 0;
    }

    private static string Local(DateTimeOffset time) =>
        time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
