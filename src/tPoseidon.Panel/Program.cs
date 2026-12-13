using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var options = LaunchOptions.Parse(args);
        if (options.Problem is { } problem)
        {
            Console.Error.WriteLine(problem);
            Console.Error.WriteLine(LaunchOptions.Usage);
            return 2;
        }

        LaunchOptions.Current = options;
        var paths = InstallPaths.Resolve(options.Home);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteCrash(paths, e.ExceptionObject);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();

    private static void WriteCrash(InstallPaths paths, object error)
    {
        Directory.CreateDirectory(paths.Logs);
        File.WriteAllText(Path.Combine(paths.Logs, "panel-crash.log"), $"{DateTime.Now:O}{Environment.NewLine}{error}");
    }
}

public sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Light;
        Styles.Add(new FluentTheme());
        GameSkin.Register(Styles);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var options = LaunchOptions.Current;
            Loc.Register(typeof(App).Assembly);
            Loc.Register(typeof(GameSkin).Assembly);
            var preferences = PanelPreferences.Load(out var problem);
            if (options.Language is { } language && language != preferences.Language)
            {
                preferences.Language = language;
                preferences.TrySave();
            }

            Loc.SetLanguage(Loc.Resolve(preferences.Language));
            PanelFonts.Follow();
            Motion.Shared.SetReduced(preferences.ReduceAnimations || options.Reduce);
            var host = new PanelHost(InstallPaths.Resolve(options.Home));
            host.Reload();
            if (options.FirstSetup && !host.IsSetUp)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                FirstSetup(desktop, host, () => OpenPanel(desktop, host, preferences, problem, start: true));
            }
            else
            {
                OpenPanel(desktop, host, preferences, problem, start: false);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void FirstSetup(IClassicDesktopStyleApplicationLifetime desktop, PanelHost host, Action open)
    {
        var setup = new SetupWindow(host.Paths, installer: true) { WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var opened = false;
        setup.Completed += start =>
        {
            if (start)
            {
                opened = true;
                host.Reload();
                open();
            }
        };
        setup.Closed += (_, _) =>
        {
            if (!opened)
            {
                desktop.Shutdown();
            }
        };
        desktop.MainWindow = setup;
    }

    private static void OpenPanel(IClassicDesktopStyleApplicationLifetime desktop, PanelHost host, PanelPreferences preferences, string? problem, bool start)
    {
        var options = LaunchOptions.Current;
        var running = desktop.MainWindow is not null;
        var main = new MainWindow(host, preferences);
        var bubble = new BubbleShell(main, host, preferences);
        main.FirstShown += bubble.Start;
        main.Closed += (_, _) =>
        {
            bubble.Retire();
            desktop.Shutdown();
        };
        void AfterIntro()
        {
            if (problem is not null)
            {
                LogHub.Write(LogHub.PanelSource, LogLevel.Warn, problem);
            }

            if (start)
            {
                _ = main.Tools.StartAllAsync();
            }
            else if (options.Setup || !host.IsSetUp)
            {
                main.OpenSetup();
            }
            else
            {
                main.ShowWhatsNewIfDue();
            }
        }

        if (options.NoSplash)
        {
            main.FirstShown += AfterIntro;
            desktop.MainWindow = main;
            if (running)
            {
                main.Show();
            }
        }
        else
        {
            var splash = new IntroWindow(_ => desktop.MainWindow = main);
            splash.Closed += (_, _) => AfterIntro();
            splash.Bind(main);
            splash.PlaceOverScreenCenter();
            splash.Opened += (_, _) =>
            {
                main.Show();
                splash.Activate();
                splash.Aim();
            };
            desktop.MainWindow = splash;
            if (running)
            {
                splash.Show();
            }
        }
    }
}

public sealed record LaunchOptions(string? Home, bool Setup, bool NoSplash, bool Reduce, string? Problem, bool FirstSetup = false, string? Language = null)
{
    public static string Usage => Loc.T(Str.ProgramUsageTposeidonPanelHomeFolder);

    public static LaunchOptions Current { get; set; } = new(null, false, false, false, null);

    public static LaunchOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? home = null;
        string? language = null;
        bool setup = false, noSplash = false, reduce = false, firstSetup = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--home" when i + 1 < args.Length:
                    home = args[++i];
                    break;
                case "--setup":
                    setup = true;
                    break;
                case "--first-setup":
                    firstSetup = true;
                    break;
                case "--language" when i + 1 < args.Length && Loc.IsKnown(args[i + 1]):
                    language = args[++i];
                    break;
                case "--no-splash":
                    noSplash = true;
                    break;
                case "--reduce-animations":
                    reduce = true;
                    break;
                default:
                    return new LaunchOptions(null, false, false, false, Loc.F(Str.ProgramUnknownOption, args[i]));
            }
        }

        return new LaunchOptions(home, setup, noSplash, reduce, null, firstSetup, language);
    }
}
