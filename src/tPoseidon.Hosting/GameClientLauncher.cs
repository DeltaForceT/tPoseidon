using System.Globalization;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Logs;
using tPoseidon.Hosting.Processes;

namespace tPoseidon.Hosting;

public static class GameClientLauncher
{
    public static string LaunchArgument(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var launch = settings.Launch;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{ClientFolder.Service(settings)},{launch.Account},{launch.ServerDescription},{launch.WorldName},{launch.GroupName},{launch.WorldId},{settings.Network.PublicAddress}|world|group|{settings.Ports.Lobby}");
    }

    public static readonly TimeSpan QuickExitWindow = TimeSpan.FromSeconds(10);

    public const string WineLogName = "client-wine";

    public static ClientLaunch Launch(HostSettings settings, InstallPaths? paths = null, IClientProcessRunner? runner = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireAccount(settings);
        DatabaseAdmin.IssueLaunchTicket(settings.Database, settings.Launch.Account, NetworkAddresses.OfThisComputer());
        return Start(settings, paths, runner ?? new SystemClientProcessRunner(), true);
    }

    public static ClientLaunch LaunchWithTicket(HostSettings settings, InstallPaths? paths = null, IClientProcessRunner? runner = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireAccount(settings);
        return Start(settings, paths, runner ?? new SystemClientProcessRunner(), false);
    }

    public static ClientStartCommand Command(string? wine, string executable, string launchArgument, string workingDirectory, string? logFile) =>
        wine is null
            ? new ClientStartCommand(executable, [launchArgument], workingDirectory, null)
            : new ClientStartCommand(wine, [executable, launchArgument], workingDirectory, logFile);

    public static async Task<string?> WatchAsync(IClientProcess process, string? logFile, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(process);
        var finished = await Task.WhenAny(process.Finished, Task.Delay(window)).ConfigureAwait(false);
        if (finished != process.Finished)
        {
            return null;
        }

        var where = logFile is null ? "" : Loc.F(HostStr.HostGameClientLauncherSee, new PersonalPaths().Hide(logFile));
        return Loc.F(HostStr.HostGameClientLauncherTheGameClientClosedRight, where);
    }

    private static void RequireAccount(HostSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Launch.Account))
        {
            throw new HostingException(Loc.T(HostStr.HostGameClientLauncherNoGameAccountIsSet));
        }
    }

    public static bool ApplyDisplay(HostSettings settings, string executable, string service, IClientProcessRunner? runner = null, string? wine = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Launch.Display is not { } display)
        {
            return false;
        }

        var company = ClientSetupProfile.CompanyIn(File.ReadAllBytes(executable))
            ?? throw new HostingException(Loc.T(HostStr.HostGameClientLauncherThisClientDoesNotSay), Loc.T(HostStr.HostGameClientLauncherUseTheKrClient), null);
        var profile = new ClientSetupProfile(company, ClientSetupProfile.NameFor(service));
        if (OperatingSystem.IsWindows())
        {
            RegistryClientDisplay.Write(profile, display);
        }
        else
        {
            WineClientDisplay.Write(runner ?? new SystemClientProcessRunner(), wine ?? FindWine(), profile, display);
        }

        return true;
    }

    private static string FindWine() =>
        ToolRunner.FindOnPath("wine")
            ?? throw new HostingException(Loc.T(HostStr.HostGameClientLauncherTheGameClientIsA));

    private static ClientLaunch Start(HostSettings settings, InstallPaths? paths, IClientProcessRunner runner, bool ownServer)
    {
        var check = ClientFolder.Check(settings.ClientFolder);
        if (!check.Ok)
        {
            throw new HostingException(Loc.F(HostStr.HostClientFolderTheClientFolderIsNot, settings.ClientFolder, string.Join("; ", check.Problems)));
        }

        var executable = Path.Combine(settings.ClientFolder, check.Executable);
        var plan = Content.ContentPlayStep.PrepareClient(settings, executable);
        IReadOnlyList<string> notes = [];
        ClientAddressPatch.Apply(executable, settings.Network.PublicAddress, settings.Ports.Lobby, settings.ShopEnabled ? settings.Ports.Shop : 0, settings.StorageWeightLimit);
        if (ownServer && paths is not null)
        {
            notes = Content.ContentPlayStep.Describe(Content.ContentPlayStep.Apply(paths, settings, () => RunningClient.IsRunning(executable)));
            ClientGoodsStep.ApplyToClient(paths, settings);
        }

        var wine = OperatingSystem.IsWindows() ? null : FindWine();
        ApplyDisplay(settings, executable, plan.Service, runner, wine);
        var logFile = wine is null || paths is null ? null : paths.LogFile(WineLogName);
        var command = Command(wine, executable, LaunchArgument(settings), settings.ClientFolder, logFile);
        var process = runner.Start(command);
        var closed = WatchAsync(process, logFile, QuickExitWindow);
        return new ClientLaunch($"{settings.Network.PublicAddress}:{settings.Ports.Lobby}", closed) { Notes = notes };
    }
}
