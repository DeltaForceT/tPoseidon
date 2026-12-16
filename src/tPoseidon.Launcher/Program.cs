using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using tPoseidon.Hosting;
using tPoseidon.LauncherKit;
using tPoseidon.Ui;

namespace tPoseidon.Launcher;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (LauncherSwap.TryRun(args, new ProcessSwapHost(), out var swapped))
        {
            return swapped == SwapResult.Failed ? 1 : 0;
        }

        Loc.SetLanguage(Loc.Resolve(Environment.GetEnvironmentVariable("TPOSEIDON_LANG")));
        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteCrash(e.ExceptionObject);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();

    internal static LauncherSelfUpdater? SelfUpdaterFor(Branding? branding, ClientUpdater updater)
    {
        if (branding?.Spec.LauncherVersion is not { } version || Environment.ProcessPath is not { } executable)
        {
            return null;
        }

        HelperCopy.RemoveFinished();
        return new LauncherSelfUpdater(AppContext.BaseDirectory, version, Path.GetFileName(executable), updater, new ProcessSwapHost());
    }

    private static void WriteCrash(object error)
    {
        var folder = Path.GetDirectoryName(LauncherSettings.DefaultPath)!;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "launcher-crash.log"), $"{DateTime.Now:O}{Environment.NewLine}{error}");
    }
}

public sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Skins.Register(Styles);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = Open(desktop.Args ?? [], desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Window Open(string[] args, IClassicDesktopStyleApplicationLifetime desktop)
    {
        Branding? branding;
        try
        {
            branding = Branding.Find(AppContext.BaseDirectory);
        }
        catch (HostingException ex)
        {
            return new BrokenBrandingWindow(ex);
        }

        var path = LauncherSettings.PathFor(branding);
        var acceptance = NoticeAcceptance.ForSettingsFolder(branding?.SettingsFolderName);
        if (!acceptance.IsCurrent)
        {
            return new ClientNoticeWindow(acceptance, () =>
            {
                var main = Build(args, branding, path);
                desktop.MainWindow = main;
                main.Show();
            });
        }

        return Build(args, branding, path);
    }

    private static LauncherWindow Build(string[] args, Branding? branding, string path)
    {
        var settings = LauncherSettings.Load(path, out var problem);
        IClientSetupStore? setup = OperatingSystem.IsWindows() ? new RegistryClientSetupStore() : null;
        var updater = new ClientUpdater(HttpUpdateSource.Create(), TimeSpan.FromSeconds(2));
        var model = new LauncherModel(settings, path, new HttpTicketService(), new LocalClientHost(), updater, branding, setup, Program.SelfUpdaterFor(branding, updater));
        var startupFile = args.FirstOrDefault(arg => arg.EndsWith(ServerFile.Extension, StringComparison.OrdinalIgnoreCase));
        if (startupFile is not null)
        {
            model.ImportServerFile(startupFile);
        }

        if (problem is not null)
        {
            model.ReportProblem(problem);
        }

        return new LauncherWindow(model);
    }
}
