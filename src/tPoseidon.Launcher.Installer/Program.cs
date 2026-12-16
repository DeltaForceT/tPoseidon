using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using tPoseidon.Hosting;
using tPoseidon.LauncherKit;
using tPoseidon.Ui;

namespace tPoseidon.Launcher.Installer;

public static class Program
{
    public const string RemoveArgument = "/remove";

    [STAThread]
    public static int Main(string[] args)
    {
        Arguments = args;
        Loc.SetLanguage(Loc.Resolve(Environment.GetEnvironmentVariable("TPOSEIDON_LANG")));
        IsServer = ForServer(args);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static string[] Arguments { get; private set; } = [];

    public static bool IsServer { get; private set; }

    private static bool ForServer(string[] args)
    {
        try
        {
            return args.Length == 2 && args[0] == RemoveArgument
                ? InstallPlan.Read(Path.Combine(args[1], InstallPlan.RecordFileName)).IsServer
                : Environment.ProcessPath is { } executable && InstallerPayload.TryRead(executable) is { Header.IsServer: true };
        }
        catch (Exception ex) when (ex is HostingException or IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
}

public sealed class App : Application
{
    public override void Initialize()
    {
        var server = Program.IsServer;
        RequestedThemeVariant = server ? ThemeVariant.Light : ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        if (server)
        {
            GameSkin.Register(Styles);
        }
        else
        {
            Skins.Register(Styles);
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (Open(Program.Arguments) is { } window)
            {
                desktop.MainWindow = window;
            }
            else
            {
                desktop.Shutdown();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Window? Open(string[] args)
    {
        try
        {
            var executable = Environment.ProcessPath ?? throw new InstallerException(Loc.T(InstallerStr.InstallerProgramTheInstallerCannotFindItself));
            var payload = InstallerPayload.TryRead(executable);
            if (payload is not null)
            {
                return payload.Header.IsServer ? ServerMode(payload) : InstallMode(payload);
            }

            if (args.Length == 1 && args[0] == InstallPlan.UninstallArgument)
            {
                Relaunch(executable);
                return null;
            }

            if (args.Length == 2 && args[0] == Program.RemoveArgument)
            {
                return RemoveMode(args[1]);
            }

            throw new InstallerException(Loc.T(InstallerStr.InstallerProgramThisProgramHasNoLauncher));
        }
        catch (Exception ex) when (ex is InstallerException or HostingException or IOException or InvalidDataException)
        {
            return SetupWindow.Failure(ex.Message);
        }
    }

    private static SetupWindow InstallMode(InstallerPayload payload)
    {
        var header = payload.Header;
        var plan = InstallPlan.Create(header, InstallLocations.ForCurrentUser());
        var logo = ReadEntry(payload, header.Logo);
        var icon = ReadEntry(payload, header.Icon);
        var services = Services(payload);
        return new SetupWindow(
            Loc.F(InstallerStr.InstallerProgramSetup, header.ServerName),
            logo,
            icon,
            header.AccentColor,
            Loc.F(InstallerStr.InstallerProgramInstallForYourWindowsAccount, header.ServerName),
            plan.Folder,
            Loc.T(InstallerStr.InstallerProgramInstall),
            progress =>
            {
                using var zip = payload.OpenZip();
                Installer.Install(plan, zip, services, progress);
                return Loc.F(InstallerStr.InstallerProgramIsInstalledUseTheShortcut, header.ServerName);
            },
            (Loc.T(InstallerStr.InstallerProgramStartNow), () => Process.Start(new ProcessStartInfo(plan.ExecutablePath) { UseShellExecute = true, WorkingDirectory = plan.Folder })?.Dispose()),
            NoticeAcceptance.ForSettingsFolder(FileNames.Safe(header.ServerName)));
    }

    private static ServerSetupWindow ServerMode(InstallerPayload payload)
    {
        var header = payload.Header;
        var locations = InstallLocations.ForCurrentUser();
        var services = Services(payload);
        var bytes = ServerSetup.PackageBytes(payload);
        return new ServerSetupWindow(header.Version, ServerSetup.DefaultFolder(locations, services.Registry), ServerIcon(), new ServerSetupActions(
            folder => ServerSetup.Check(folder, bytes, services.Running),
            (choice, progress) =>
            {
                using var zip = payload.OpenZip();
                Installer.Install(InstallPlan.CreateServer(header, choice.Folder, locations, choice.StartMenu, choice.Desktop), zip, services, progress);
            },
            LaunchPanel,
            NoticeAcceptance.ForSettingsFolder(null)));
    }

    private static void LaunchPanel(string folder, bool fresh)
    {
        var info = new ProcessStartInfo(Path.Combine(folder, InstallPlan.ServerExecutable)) { UseShellExecute = false, WorkingDirectory = folder };
        info.ArgumentList.Add("--language");
        info.ArgumentList.Add(Loc.Language);
        if (fresh)
        {
            info.ArgumentList.Add("--first-setup");
        }

        Process.Start(info)?.Dispose();
    }

    private static byte[]? ServerIcon()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("server.ico");
        if (stream is null)
        {
            return null;
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static ServerRemoveWindow ServerRemoveMode(InstallPlan plan)
    {
        var services = Services(null);
        var window = new ServerRemoveWindow(plan.Folder, ServerIcon(), withData => Task.Run(() => Installer.Uninstall(plan, services, withData)));
        window.Closed += (_, _) => RemoveWorkFolder();
        return window;
    }

    private static Window RemoveMode(string folder)
    {
        var plan = InstallPlan.Read(Path.Combine(folder, InstallPlan.RecordFileName));
        if (plan.IsServer)
        {
            return ServerRemoveMode(plan);
        }

        var services = Services(null);
        var window = new SetupWindow(
            Loc.F(InstallerStr.InstallerProgramRemove, plan.Uninstall.DisplayName),
            null,
            null,
            "#5B9DFF",
            Loc.F(InstallerStr.InstallerProgramRemoveFromThisComputerYour, plan.Uninstall.DisplayName),
            plan.Folder,
            Loc.T(InstallerStr.InstallerProgramRemove2),
            _ =>
            {
                Installer.Uninstall(plan, services);
                return Loc.F(InstallerStr.InstallerProgramWasRemoved, plan.Uninstall.DisplayName);
            },
            null);
        window.Closed += (_, _) => RemoveWorkFolder();
        return window;
    }

    private static void RemoveWorkFolder()
    {
        var work = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        Process.Start(CleanUp(work))?.Dispose();
    }

    public static ProcessStartInfo CleanUp(string work) =>
        new("cmd.exe", $"/s /c \"ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{work}\"\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        };

    private static void Relaunch(string executable)
    {
        var folder = Path.GetDirectoryName(executable)!;
        var work = Path.Combine(Path.GetTempPath(), "tposeidon-uninstall-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var copy = Path.Combine(work, InstallPlan.UninstallerFileName);
        File.Copy(executable, copy);
        var info = new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = work };
        info.ArgumentList.Add(Program.RemoveArgument);
        info.ArgumentList.Add(folder);
        Process.Start(info)?.Dispose();
    }

    private static InstallerServices Services(InstallerPayload? payload)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new InstallerException(Loc.T(InstallerStr.InstallerProgramThisInstallerIsForWindows));
        }

        return new InstallerServices(new DiskInstallFiles(payload), new ProcessRunningCheck(), new WindowsShortcutWriter(), new WindowsUninstallRegistry());
    }

    private static byte[]? ReadEntry(InstallerPayload payload, string path)
    {
        using var zip = new System.IO.Compression.ZipArchive(payload.OpenZip(), System.IO.Compression.ZipArchiveMode.Read);
        var entry = zip.GetEntry(path);
        if (entry is null)
        {
            return null;
        }

        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
