using System.Globalization;
using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Common;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Updates;

namespace tPoseidon.Cli.Commands;

internal static class UpdateCommand
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(30);

    public static async Task<int> RunAsync(InstallPaths paths, CommandLine commandLine, Prompt prompt, CancellationToken ct)
    {
        var action = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : "check";
        return action switch
        {
            "check" => await CheckAsync(paths, commandLine, ct).ConfigureAwait(false),
            "install" => await InstallAsync(paths, commandLine, prompt, ct).ConfigureAwait(false),
            "status" => Status(paths, commandLine),
            "apply" => await ApplyAsync(paths, commandLine, ct).ConfigureAwait(false),
            "recover" => await RecoverAsync(paths, commandLine, ct).ConfigureAwait(false),
            _ => throw new CliException(Loc.F(CliStr.CliUpdateCommandUnknownUpdateActionUseCheck, action)),
        };
    }

    public static void WriteHelp()
    {
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandUpdateOptions));
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandUpdateCheckLookForA));
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandUpdateInstallChannelStableBeta));
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandDownloadCheckTheSignatureWarn));
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandStartAndCheckGoesBack));
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandUpdateStatusShowTheResult));
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandUpdateRecoverPutTheEarlier));
    }

    private static async Task<int> CheckAsync(InstallPaths paths, CommandLine commandLine, CancellationToken ct)
    {
        commandLine.RejectUnknown("channel");
        var (service, _) = Open(paths, commandLine);
        Console.WriteLine(Loc.F(CliStr.CliUpdateCommandTposeidonIsInstalledChannel, service.InstalledVersion, service.Settings.Channel.ToString().ToLowerInvariant()));
        var offer = await Find(service, ct).ConfigureAwait(false);
        if (offer is null)
        {
            Console.WriteLine(Loc.T(CliStr.CliUpdateCommandYouAreUpToDate));
            return 0;
        }

        Console.WriteLine(Loc.F(CliStr.CliUpdateCommandVersionIsAvailable, offer.Version));
        foreach (var line in offer.Release.Notes.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(12))
        {
            Console.WriteLine("  " + line);
        }

        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandInstallItWithTposeidonUpdate));
        return 0;
    }

    private static async Task<int> InstallAsync(InstallPaths paths, CommandLine commandLine, Prompt prompt, CancellationToken ct)
    {
        commandLine.RejectUnknown("channel", "countdown");
        var (service, settings) = Open(paths, commandLine);
        var countdown = settings.Updates.CountdownMinutes;
        if (commandLine.Option("countdown") is { } text && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out countdown) || countdown > UpdateSettings.MaxCountdownMinutes))
        {
            throw new CliException(Loc.F(CliStr.CliUpdateCommandCountdownMustBeAWhole, UpdateSettings.MaxCountdownMinutes));
        }

        var offer = await Find(service, ct).ConfigureAwait(false);
        if (offer is null)
        {
            Console.WriteLine(Loc.F(CliStr.CliUpdateCommandTposeidonIsInstalledAndUp, service.InstalledVersion));
            return 0;
        }

        var host = new SystemUpdateHost(paths, settings);
        if (host.ServersRunning())
        {
            Console.WriteLine(settings.Updates.CanSendNotice
                ? Loc.F(CliStr.CliUpdateCommandTheServersAreRunningPlayers, countdown)
                : Loc.T(CliStr.CliUpdateCommandTheServersAreRunningAnd));
        }

        if (!prompt.Confirm(Loc.F(CliStr.CliUpdateCommandInstallTposeidonNow, offer.Version), defaultValue: true))
        {
            Console.WriteLine(Loc.T(CliStr.CliUpdateCommandNothingWasChanged));
            return 0;
        }

        var options = service.OptionsFor(!commandLine.NoBackup, null, countdown);
        var progress = new Progress<double>(done => Console.Write(Loc.F(CliStr.CliUpdateCommandRdownloadingP0, done)));
        await service.InstallAsync(offer, options, host, Environment.ProcessId, progress, Console.WriteLine, null, ct).ConfigureAwait(false);
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliUpdateCommandTheUpdateContinuesInThe));
        return 0;
    }

    private static int Status(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown();
        var result = UpdateService.LastResult(paths);
        Console.WriteLine(result is null ? Loc.T(CliStr.CliUpdateCommandNoUpdateHasBeenInstalled) : $"{result.At.ToLocalTime():yyyy-MM-dd HH:mm}  {result.Outcome}: {result.Message}");
        Console.WriteLine(Loc.F(CliStr.CliUpdateCommandLog, new UpdateWork(paths).LogFile));
        return result is { Outcome: UpdateOutcome.RolledBack or UpdateOutcome.RollbackFailed } ? 1 : 0;
    }

    private static async Task<int> ApplyAsync(InstallPaths paths, CommandLine commandLine, CancellationToken ct)
    {
        commandLine.RejectUnknown("pid");
        if (!int.TryParse(commandLine.Option("pid"), NumberStyles.None, CultureInfo.InvariantCulture, out var processId))
        {
            throw new CliException(Loc.T(CliStr.CliUpdateCommandUpdateApplyNeedsPidProcess));
        }

        var result = await UpdateApplier.RunAsync(paths, processId, new ProcessApplyHost(), null, ct).ConfigureAwait(false);
        Console.WriteLine(result.Message);
        return result.Outcome == UpdateOutcome.Updated ? 0 : 1;
    }

    private static async Task<int> RecoverAsync(InstallPaths paths, CommandLine commandLine, CancellationToken ct)
    {
        commandLine.RejectUnknown();
        var result = await UpdateApplier.RecoverAsync(paths, new ProcessApplyHost(), null, ct).ConfigureAwait(false);
        Console.WriteLine(result.Message);
        return result.Outcome == UpdateOutcome.RolledBack ? 0 : 1;
    }

    private static (UpdateService Service, HostSettings Settings) Open(InstallPaths paths, CommandLine commandLine)
    {
        var settings = CommandSupport.LoadSettings(paths);
        if (commandLine.Option("channel") is { } channel)
        {
            settings.Updates.Channel = channel.ToLowerInvariant() switch
            {
                "stable" => ReleaseChannel.Stable,
                "beta" => ReleaseChannel.Beta,
                _ => throw new CliException(Loc.T(CliStr.CliUpdateCommandChannelMustBeStableOr)),
            };
        }

        var http = new HttpClient { Timeout = RequestTimeout };
        return (UpdateService.Create(paths, settings, http), settings);
    }

    private static async Task<UpdateOffer?> Find(UpdateService service, CancellationToken ct)
    {
        var check = await service.CheckAsync(ct).ConfigureAwait(false);
        return check.Failed ? throw new CliException(check.Problem!) : check.Offer;
    }

    private sealed class InlineProgress : IProgress<double>
    {
        private int _last = -1;

        public void Report(double value)
        {
            var percent = (int)(value * 100);
            if (percent / 10 != _last / 10 || _last < 0)
            {
                Console.Write(Loc.F(CliStr.CliUpdateCommandRdownloading, percent));
            }

            _last = percent;
        }
    }
}
