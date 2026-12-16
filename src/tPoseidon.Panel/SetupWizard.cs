using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Npgsql;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting;
using tPoseidon.Hosting.ClientScan;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Panel;

public sealed class SetupState
{
    public SetupState(InstallPaths paths, HostSettings settings)
    {
        Paths = paths;
        Settings = settings;
    }

    public InstallPaths Paths { get; }

    public HostSettings Settings { get; }

    public string AdminConnection { get; set; } = "";

    public string DatabaseName { get; set; } = DatabaseSettings.DefaultDatabaseName;

    public string DatabaseServer { get; set; } = "";

    public string Account { get; set; } = "admin";

    public string Password { get; set; } = "";

    public string PlayWith { get; set; } = "";
}

public static class OsHint
{
    public static string Name => OperatingSystem.IsWindows() ? Loc.T(Str.SetupWizardWindows) : OperatingSystem.IsMacOS() ? "macOS" : Loc.T(Str.SetupWizardLinux);

    public static string Firewall(IReadOnlyList<int> ports) =>
        OperatingSystem.IsWindows() ? Loc.T(Str.SetupWizardWindowsDefenderFirewallAdvancedSetti)
        : OperatingSystem.IsMacOS() ? Loc.T(Str.SetupWizardSystemSettingsNetworkFirewallOptions)
        : Loc.F(Str.SetupWizardForUfwSudoUfwAllow, string.Join(',', ports));

    public static string InstallGuide => Loc.T(Str.SetupWizardIfItIsnTInstalled);
}

public sealed class ChoiceCard : Border
{
    private readonly Border _ring = new() { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
    private readonly Border _dot = new() { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public ChoiceCard(string title, string description)
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(14, 10);
        _ring.Child = _dot;
        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        text.Children.Add(new TextBlock { Text = description, Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap });
        var dock = new DockPanel();
        DockPanel.SetDock(_ring, Dock.Left);
        dock.Children.Add(_ring);
        dock.Children.Add(text);
        Child = dock;
        PointerPressed += (_, _) => Chosen?.Invoke();
        Selected = false;
    }

    public event Action? Chosen;

    public bool Selected
    {
        set
        {
            Background = value ? Tokens.Selection : Tokens.Surface1;
            BorderBrush = value ? Tokens.Accent : Tokens.BorderSubtle;
            _ring.BorderBrush = value ? Tokens.Accent : Tokens.TextMuted;
            _dot.Background = value ? Tokens.Accent : Brushes.Transparent;
        }
    }
}

public abstract class WizardPage : StackPanel
{
    protected WizardPage()
    {
        Spacing = 14;
        Margin = new Thickness(28, 4, 28, 16);
    }

    public abstract string Title { get; }

    public abstract string Subtitle { get; }

    public virtual string? StepName => null;

    public virtual string NextText => Loc.T(Str.LauncherWizardWindowNext);

    public virtual bool CanContinue => true;

    public virtual bool CanGoBack => true;

    public virtual bool HidesFooter => false;

    public event Action? StateChanged;

    public virtual Task<bool> LeaveAsync() => Task.FromResult(true);

    public virtual void Entered()
    {
    }

    public virtual void Left()
    {
    }

    protected void RaiseState() => StateChanged?.Invoke();

    internal static TextBox Box(string text, string? watermark = null, bool password = false, double width = double.NaN)
    {
        var box = new TextBox { Text = text, Watermark = watermark, Height = 24, MinHeight = 0, Padding = new Thickness(6, 2), VerticalContentAlignment = VerticalAlignment.Center, Width = width, HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left };
        if (password)
        {
            box.PasswordChar = '●';
        }

        return box;
    }

    protected static Control Labeled(string label, Control control, string? hint = null)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = label, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary });
        stack.Children.Add(control);
        if (hint is not null)
        {
            stack.Children.Add(new TextBlock { Text = hint, FontSize = 10.5, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap });
        }

        return stack;
    }

    internal static void Mark(TextBox box, bool bad)
    {
        if (bad)
        {
            box.Classes.Add("bad");
        }
        else
        {
            box.Classes.Remove("bad");
        }
    }

    protected static TextBlock Note(string text) =>
        new() { Text = text, Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
}

public sealed class WelcomePage : WizardPage
{
    private readonly SetupState _state;
    private readonly Banner _result = new();

    public WelcomePage(SetupState state)
    {
        _state = state;
        Spacing = 16;
        Children.Add(new Image { Source = new Bitmap(AssetLoader.Open(PanelAssets.Uri("logo-1024.png"))), Width = 330, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4) });
        Children.Add(new TextBlock { Text = Loc.T(Str.SetupWizardAFewQuestionsThenYour), TextWrapping = TextWrapping.Wrap, FontSize = 14 });
        var needs = new StackPanel { Spacing = 8 };
        needs.Children.Add(Need(Loc.T(Str.SetupWizardYourOwnGameClientFolder), Loc.T(Str.SetupWizardTposeidonReadsTheGameData)));
        needs.Children.Add(Need(Loc.F(Str.SetupWizardPostgresqlOrNewer, DatabaseAdmin.MinimumMajorVersion), Loc.T(Str.SetupWizardItStoresAccountsAndCharacters)));
        needs.Children.Add(Need(Loc.T(Str.SetupWizardANameAndPasswordFor), Loc.T(Str.SetupWizardYouCanAddAGm)));
        Children.Add(new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 12), Child = needs });
        Children.Add(_result);
    }

    public override string Title => Loc.T(Str.SetupWizardWelcome);

    public override string Subtitle => Loc.T(Str.SetupWizardSetUpYourOwnServer);

    public override string NextText => Loc.T(Str.SetupWizardGetStarted);

    public override Task<bool> LeaveAsync()
    {
        if (new ServerSupervisor(_state.Paths, _state.Settings).AnyRunning())
        {
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardTheServersAreRunning), Loc.T(Str.SetupWizardStopThemFromThePanel));
            return Task.FromResult(false);
        }

        _result.Hide();
        return Task.FromResult(true);
    }

    private static DockPanel Need(string title, string detail)
    {
        var dock = new DockPanel();
        var icon = Tokens.Glyphs(Glyph.Check, 13, Tokens.Success);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 10, 0);
        DockPanel.SetDock(icon, Dock.Left);
        dock.Children.Add(icon);
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        text.Children.Add(Note(detail));
        dock.Children.Add(text);
        return dock;
    }
}

public sealed class ClientPage : WizardPage
{
    private readonly SetupState _state;
    private readonly TextBox _path;
    private readonly Banner _result = new();
    private readonly ClientScanView _scan = new(new ClientScanModel(ClientScanner.Default));

    public ClientPage(SetupState state)
    {
        _state = state;
        _scan.ContextSource = CurrentContext;
        _path = Box(state.Settings.ClientFolder);
        _path.TextChanged += (_, _) => { _result.Hide(); Mark(_path, false); };
        var browse = new Button { Content = Loc.T(Str.SetupWizardBrowse), Height = 22, MinHeight = 0, Padding = new Thickness(14, 0), VerticalContentAlignment = VerticalAlignment.Center };
        browse.Classes.Add("secondary");
        browse.Click += async (_, _) => await BrowseAsync().ConfigureAwait(true);
        var check = new Button { Content = Loc.T(Str.SetupWizardCheckFolder), Height = 22, MinHeight = 0, Padding = new Thickness(14, 0), VerticalContentAlignment = VerticalAlignment.Center };
        check.Classes.Add("secondary");
        check.Click += async (_, _) => await ValidateAndScanAsync().ConfigureAwait(true);
        var row = new DockPanel { LastChildFill = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(6, 0, 0, 0) };
        buttons.Children.Add(browse);
        buttons.Children.Add(check);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        row.Children.Add(_path);
        Children.Add(Labeled(Loc.T(Str.SetupWizardClientFolder), row, Loc.T(Str.SetupWizardTheFolderThatContainsThe)));
        Children.Add(_result);
        Children.Add(_scan);
    }

    public ClientScanView Scan => _scan;

    public override string Title => Loc.T(Str.PanelPagesGameClient);

    public override string Subtitle => Loc.T(Str.SetupWizardTposeidonReadsTheGameData2);

    public override string StepName => Loc.T(Str.PanelPagesGameClient);

    public bool Validate()
    {
        var text = (_path.Text ?? "").Trim().Trim('"');
        if (text.Length == 0)
        {
            Mark(_path, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardChooseYourClientFolder), Loc.T(Str.SetupWizardPasteTheFolderPathOr));
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(text);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Mark(_path, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardThatIsNotAFolder), ex.Message);
            return false;
        }

        var check = ClientFolder.Check(full);
        if (!check.Ok)
        {
            Mark(_path, true);
            var problems = string.Join("; ", check.Problems);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardThatDoesNotLookLike), Loc.F(Str.SetupWizardPickTheFolderYouInstalled, char.ToUpperInvariant(problems[0]), problems[1..]));
            return false;
        }

        Mark(_path, false);
        _state.Settings.ClientFolder = full;
        _state.Settings.ClientExecutable = check.Executable;
        _result.Show(BannerKind.Success, Loc.T(Str.SetupWizardFoundTheClient), Loc.F(Str.SetupWizardAndTheDataFolderAre, check.Executable));
        return true;
    }

    public override Task<bool> LeaveAsync() => Task.FromResult(Validate());

    public override void Entered()
    {
        if (_state.Settings.ClientFolder.Length > 0)
        {
            _ = ValidateAndScanAsync();
        }
    }

    public async Task ValidateAndScanAsync()
    {
        if (Validate() && CurrentContext() is { } context)
        {
            if (ServerClientData.ClientChanged(_state.Settings))
            {
                try
                {
                    ServerClientData.Ensure(_state.Paths, _state.Settings);
                    var restored = ServerClientData.RestoreClient(_state.Settings);
                    _result.Show(BannerKind.Info, restored.Message, Loc.T(Str.SetupWizardTheServerKeepsItsOwn));
                }
                catch (PlayFailure failure)
                {
                    _result.Show(BannerKind.Warning, failure.Message, failure.Hint ?? "");
                }
            }

            await _scan.ScanAsync(context).ConfigureAwait(true);
        }
    }

    private ClientScanContext? CurrentContext() =>
        _state.Settings.ClientFolder.Length == 0 ? null : new ClientScanContext(_state.Settings.ClientFolder, _state.Settings.Launch.EffectiveService, null, 0, libConfigCopy: () => ServerClientData.Ensure(_state.Paths, _state.Settings));

    private async Task BrowseAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return;
        }

        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Loc.T(Str.SetupWizardChooseYourGameClientFolder), AllowMultiple = false }).ConfigureAwait(true);
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } local)
        {
            _path.Text = local;
            await ValidateAndScanAsync().ConfigureAwait(true);
        }
    }
}

public sealed class PlayersPage : WizardPage
{
    private readonly PlayerAudienceEditor _editor;

    public PlayersPage(SetupState state)
    {
        _editor = new PlayerAudienceEditor(state.Settings);
        Children.Add(_editor);
    }

    public override string Title => Loc.T(Str.SetupWizardWhoWillPlay);

    public override string Subtitle => Loc.T(Str.SetupWizardThisDecidesWhichAddressThe);

    public override string StepName => Loc.T(Str.SetupWizardPlayers);

    public void Select(PlayerAudience audience) => _editor.Select(audience);

    public override Task<bool> LeaveAsync() => Task.FromResult(_editor.TryApply());
}

public sealed class DatabasePage : WizardPage
{
    private const int DefaultPostgresPort = 5432;
    private const string DefaultAdminLogin = "postgres";

    private readonly SetupState _state;
    private readonly TextBox _host;
    private readonly TextBox _port;
    private readonly TextBox _name;
    private readonly TextBox _adminUser = Box(DefaultAdminLogin);
    private readonly TextBox _adminPassword = Box("", Loc.T(Str.SetupWizardAdminPassword), true);
    private readonly Banner _result = new();
    private readonly Button _test = new() { Content = Loc.T(Str.SettingsPagesTestConnection), Height = 22, MinHeight = 0, Padding = new Thickness(16, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private bool _passed;

    public DatabasePage(SetupState state)
    {
        _state = state;
        var previous = string.IsNullOrEmpty(state.Settings.Database.Connection)
            ? new NpgsqlConnectionStringBuilder { Host = "localhost", Port = DefaultPostgresPort, Database = DatabaseSettings.DefaultDatabaseName }
            : new NpgsqlConnectionStringBuilder(state.Settings.Database.Connection);
        _host = Box(previous.Host ?? "localhost");
        _port = Box(previous.Port.ToString(CultureInfo.InvariantCulture), null, false, 90);
        _name = Box(previous.Database ?? DatabaseSettings.DefaultDatabaseName);
        var server = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,90,12,*") };
        Put(server, Labeled(Loc.T(Str.SettingsPagesPostgresqlHost), _host), 0);
        Put(server, Labeled(Loc.T(Str.MainWindowPort), _port), 2);
        Put(server, Labeled(Loc.T(Str.SettingsPagesDatabaseName), _name), 4);
        Children.Add(server);

        var admin = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        Put(admin, Labeled(Loc.T(Str.SetupWizardAdminLogin), _adminUser), 0);
        Put(admin, Labeled(Loc.T(Str.SetupWizardAdminPassword), _adminPassword), 2);
        Children.Add(admin);
        Children.Add(Note(Loc.T(Str.SetupWizardTposeidonCreatesItsOwnDatabase)));

        _test.Classes.Add("primary");
        _test.Click += async (_, _) => await RunTestAsync().ConfigureAwait(true);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(_test);
        Children.Add(row);
        Children.Add(_result);
        foreach (var box in new[] { _host, _port, _name, _adminUser, _adminPassword })
        {
            box.TextChanged += (_, _) => { _passed = false; _result.Hide(); Mark(box, false); RaiseState(); };
        }
    }

    public override string Title => Loc.T(Str.SettingsPagesDatabase);

    public override string Subtitle => Loc.F(Str.SetupWizardTposeidonStoresAccountsAndCharacters, DatabaseAdmin.MinimumMajorVersion);

    public override string StepName => Loc.T(Str.SettingsPagesDatabase);

    private static void Put(Grid grid, Control control, int column)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    public async Task<bool> RunTestAsync()
    {
        var host = _host.Text?.Trim() ?? "";
        var login = _adminUser.Text?.Trim() ?? "";
        var name = _name.Text?.Trim() ?? "";
        if (host.Length == 0)
        {
            Mark(_host, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SettingsPagesEnterThePostgresqlHost), Loc.T(Str.SetupWizardUseLocalhostIfPostgresqlRuns));
            return Fail();
        }

        if (!int.TryParse(_port.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        {
            Mark(_port, true);
            _result.Show(BannerKind.Error, Loc.F(Str.SetupWizardIsNotAValidPort, _port.Text), Loc.F(Str.SetupWizardUseANumberFromTo, DefaultPostgresPort));
            return Fail();
        }

        if (name.Length == 0)
        {
            Mark(_name, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardEnterADatabaseName), Loc.F(Str.SetupWizardTposeidonCreatesItForYou, DatabaseSettings.DefaultDatabaseName));
            return Fail();
        }

        if (login.Length == 0)
        {
            Mark(_adminUser, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardEnterTheAdminLogin), Loc.F(Str.SetupWizardItIsUsually, DefaultAdminLogin));
            return Fail();
        }

        _test.IsEnabled = false;
        _result.Show(BannerKind.Info, Loc.F(Str.SetupWizardConnectingTo, host, port));
        var admin = DatabaseAdmin.AdminConnection(host, port, login, _adminPassword.Text ?? "");
        try
        {
            var version = await DatabaseAdmin.ProbeAsync(admin, CancellationToken.None).ConfigureAwait(true);
            _state.AdminConnection = admin;
            _state.DatabaseName = name;
            _state.DatabaseServer = $"{host}:{port}";
            _passed = true;
            _result.Show(BannerKind.Success, Loc.F(Str.SettingsPagesConnectedToPostgresql, version.Major, version.Minor), Loc.F(Str.SetupWizardDatabaseAndALimitedLogin, name));
            RaiseState();
            return true;
        }
        catch (DatabaseException ex)
        {
            MarkProblem(ex.Problem);
            var detail = ex.Problem == DatabaseProblem.Unreachable ? $"{ex.Hint} {OsHint.InstallGuide}" : ex.Hint;
            _result.Show(BannerKind.Error, ex.Summary, detail);
            return Fail();
        }
        catch (HostingException ex)
        {
            _result.Show(BannerKind.Error, ex.Summary, ex.Hint);
            return Fail();
        }
        finally
        {
            _test.IsEnabled = true;
        }
    }

    private void MarkProblem(DatabaseProblem problem)
    {
        switch (problem)
        {
            case DatabaseProblem.Unreachable:
                Mark(_host, true);
                Mark(_port, true);
                break;
            case DatabaseProblem.UnknownHost or DatabaseProblem.TimedOut:
                Mark(_host, true);
                break;
            case DatabaseProblem.WrongPassword:
                Mark(_adminPassword, true);
                break;
            case DatabaseProblem.LoginRefused or DatabaseProblem.NotAllowed:
                Mark(_adminUser, true);
                break;
            case DatabaseProblem.TooOld:
                Mark(_port, true);
                break;
        }
    }

    private bool Fail()
    {
        _passed = false;
        RaiseState();
        return false;
    }

    public override async Task<bool> LeaveAsync()
    {
        if (_passed)
        {
            return true;
        }

        return await RunTestAsync().ConfigureAwait(true);
    }
}

public sealed class PortsPage : WizardPage
{
    private readonly SetupState _state;
    private readonly (ServerDefinition Server, TextBox Box)[] _rows;
    private readonly Banner _result = new();

    public PortsPage(SetupState state)
    {
        _state = state;
        _rows = ServerCatalog.Enabled(state.Settings)
            .Select(server => (server, Box(server.Port(state.Settings.Ports).ToString(CultureInfo.InvariantCulture), null, false, 100)))
            .ToArray();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("120,100,*") };
        for (var i = 0; i < _rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = new TextBlock { Text = _rows[i].Server.Title, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
            Grid.SetRow(name, i);
            grid.Children.Add(name);
            _rows[i].Box.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(_rows[i].Box, i);
            Grid.SetColumn(_rows[i].Box, 1);
            grid.Children.Add(_rows[i].Box);
            _rows[i].Box.TextChanged += (_, _) => { _result.Hide(); foreach (var r in _rows) Mark(r.Box, false); };
        }

        Children.Add(new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 14), Child = grid });
        Children.Add(Note(Loc.T(Str.SetupWizardTheDefaultsWorkForMost)));
        Children.Add(_result);
    }

    public override string Title => Loc.T(Str.SetupWizardPorts);

    public override string Subtitle => Loc.T(Str.SetupWizardEachServerListensOnIts);

    public override string StepName => Loc.T(Str.SetupWizardPorts);

    public bool Validate()
    {
        var entries = _rows.Select(row => (row.Server.Title, row.Box.Text ?? "")).ToList();
        if (PortPlan.Validate(entries, port => PortProbe.IsListening(port, _state.Settings.Network.BindAddress)) is { } issue)
        {
            foreach (var row in _rows.Where(row => issue.Servers.Contains(row.Server.Title)))
            {
                Mark(row.Box, true);
            }

            _result.Show(BannerKind.Error, issue.Summary, issue.Hint);
            return false;
        }

        foreach (var (server, box) in _rows)
        {
            server.SetPort(_state.Settings.Ports, int.Parse(box.Text!.Trim(), NumberStyles.None, CultureInfo.InvariantCulture));
        }

        return true;
    }

    public override Task<bool> LeaveAsync() => Task.FromResult(Validate());
}

public sealed class AccountPage : WizardPage
{
    private readonly SetupState _state;
    private readonly TextBox _name;
    private readonly TextBox _password = Box("", Loc.T(Str.GmPlayersPagePassword), true);
    private readonly TextBox _confirm = Box("", Loc.T(Str.SetupWizardRepeatThePassword), true);
    private readonly TextBox _other = Box("");
    private readonly ChoiceCard _playCreated = new(Loc.T(Str.SetupWizardTheAccountIMCreating), Loc.T(Str.SetupWizardPlayStartsTheGameClient));
    private readonly ChoiceCard _playOther = new(Loc.T(Str.SetupWizardAnotherAccount), Loc.T(Str.SetupWizardOneThatAlreadyExistsIn));
    private readonly Control _otherBox;
    private readonly Banner _result = new();
    private bool _playsOther;

    public AccountPage(SetupState state)
    {
        _state = state;
        _name = Box(state.Account);
        _otherBox = Labeled(Loc.T(Str.SetupWizardExistingAccountName), _other);
        _other.Text = state.PlayWith;
        _playsOther = state.PlayWith.Length > 0;
        Children.Add(Labeled(Loc.T(Str.GmBlocksPageAccountName), _name));
        var passwords = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        var a = Labeled(Loc.T(Str.GmPlayersPagePassword), _password);
        var b = Labeled(Loc.T(Str.SetupWizardRepeatThePassword), _confirm);
        Grid.SetColumn(b, 2);
        passwords.Children.Add(a);
        passwords.Children.Add(b);
        Children.Add(passwords);
        Children.Add(Note(Loc.T(Str.SetupWizardToMakeOneOfIts)));
        Children.Add(new TextBlock { Text = Loc.T(Str.SetupWizardPlayLogsInWith), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
        _playCreated.Chosen += () => SelectPlay(false);
        _playOther.Chosen += () => SelectPlay(true);
        Children.Add(_playCreated);
        Children.Add(_playOther);
        Children.Add(_otherBox);
        SelectPlay(_playsOther);
        Children.Add(_result);
        foreach (var box in new[] { _name, _password, _confirm, _other })
        {
            box.TextChanged += (_, _) => { _result.Hide(); Mark(box, false); };
        }
    }

    public override string Title => Loc.T(Str.SetupWizardYourGameAccount);

    public override string Subtitle => Loc.T(Str.SetupWizardTheFirstAccountUsedTo);

    public override string StepName => Loc.T(Str.GmBlocksPageAccount);

    public void SelectPlay(bool other)
    {
        _playsOther = other;
        _playCreated.Selected = !other;
        _playOther.Selected = other;
        _otherBox.IsVisible = other;
        _result.Hide();
    }

    public bool Validate()
    {
        var name = _name.Text?.Trim() ?? "";
        var password = _password.Text ?? "";
        var playWith = _playsOther ? _other.Text?.Trim() ?? "" : "";
        if (_playsOther && playWith.Length == 0)
        {
            Mark(_other, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardTypeTheNameOfThe), Loc.T(Str.SetupWizardOrChooseTheAccountYou));
            return false;
        }

        if (name.Length == 0)
        {
            Mark(_name, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardTheAccountNameCannotBe));
            return false;
        }

        if (password.Length == 0)
        {
            Mark(_password, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardChooseAPasswordForThe), Loc.T(Str.SetupWizardIfTheAccountAlreadyExists));
            return false;
        }

        if (password != _confirm.Text)
        {
            Mark(_confirm, true);
            _result.Show(BannerKind.Error, Loc.T(Str.SetupWizardThePasswordsDidNotMatch), Loc.T(Str.SetupWizardTypeTheSamePasswordIn));
            return false;
        }

        _state.Account = name;
        _state.Password = password;
        _state.PlayWith = playWith;
        return true;
    }

    public override Task<bool> LeaveAsync() => Task.FromResult(Validate());
}

public sealed class CashPage : WizardPage
{
    private readonly SetupState _state;
    private readonly (string Mode, ChoiceCard Card)[] _cards;
    private readonly TextBox _start;
    private readonly Control _startBox;
    private readonly Banner _result = new();
    private string _mode = "free";

    public CashPage(SetupState state)
    {
        _state = state;
        _start = Box(state.Settings.ShopStartingCash.ToString(CultureInfo.InvariantCulture), null, false, 160);
        _cards =
        [
            ("free", new ChoiceCard(Loc.T(Str.SetupWizardFree), Loc.T(Str.SetupWizardEveryItemCostsNothing))),
            ("balance", new ChoiceCard(Loc.T(Str.SetupWizardBalance), Loc.T(Str.SetupWizardEachAccountHasCashThat))),
            ("disabled", new ChoiceCard(Loc.T(Str.SetupWizardDisabled), Loc.T(Str.SetupWizardTheShopCanBeBrowsed))),
        ];
        foreach (var (mode, card) in _cards)
        {
            card.Chosen += () => Select(mode);
            Children.Add(card);
        }

        _startBox = Labeled(Loc.T(Str.SetupWizardCashEveryAccountStartsWith), _start);
        Children.Add(_startBox);
        Children.Add(_result);
        _start.TextChanged += (_, _) => { _result.Hide(); Mark(_start, false); };
        Select(_cards.Any(card => card.Mode == state.Settings.ShopCash) ? state.Settings.ShopCash : "free");
    }

    public override string Title => Loc.T(Str.SetupWizardItemShopCash);

    public override string Subtitle => Loc.T(Str.SetupWizardAHostingChoiceTheOriginal);

    public override string StepName => Loc.T(Str.SetupWizardCashShop);

    public void Select(string mode)
    {
        _mode = mode;
        foreach (var (m, card) in _cards)
        {
            card.Selected = m == mode;
        }

        _startBox.IsVisible = mode == "balance";
        _result.Hide();
    }

    public override Task<bool> LeaveAsync()
    {
        long amount = 0;
        if (_mode == "balance" && !(long.TryParse(_start.Text, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && amount >= 0))
        {
            Mark(_start, true);
            _result.Show(BannerKind.Error, Loc.F(Str.SetupWizardIsNotAnAmount, _start.Text), Loc.T(Str.SetupWizardUseAWholeNumberOf));
            return Task.FromResult(false);
        }

        _state.Settings.ShopCash = _mode;
        if (_mode == "balance")
        {
            _state.Settings.ShopStartingCash = amount;
        }

        return Task.FromResult(true);
    }
}

public sealed class GuildCoinsPage : WizardPage
{
    private readonly SetupState _state;
    private readonly TextBox _coins;
    private readonly Banner _result = new();

    public GuildCoinsPage(SetupState state)
    {
        _state = state;
        _coins = Box(state.Settings.GuildCoinsPerWin.ToString(CultureInfo.InvariantCulture), null, false, 160);
        Children.Add(Labeled(Loc.T(Str.SetupWizardCoinsAGuildEarnsFor), _coins, Loc.T(Str.SetupWizardGuildsSpendCoinsInThe)));
        Children.Add(_result);
        _coins.TextChanged += (_, _) => { _result.Hide(); Mark(_coins, false); };
    }

    public override string Title => Loc.T(Str.SetupWizardGuildCoins);

    public override string Subtitle => Loc.T(Str.SetupWizardAHostingChoiceTheOriginal2);

    public override string StepName => Loc.T(Str.SetupWizardGuildCoins);

    public override Task<bool> LeaveAsync()
    {
        if (!(int.TryParse(_coins.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && GuildCoinRules.IsValid(amount)))
        {
            Mark(_coins, true);
            _result.Show(BannerKind.Error, Loc.F(Str.SetupWizardIsNotANumberOf, _coins.Text), Loc.F(Str.SetupWizardUseAWholeNumberFrom, GuildCoinRules.MaxPerWin));
            return Task.FromResult(false);
        }

        _state.Settings.GuildCoinsPerWin = amount;
        return Task.FromResult(true);
    }
}

public sealed class CharacterSlotsPage : WizardPage
{
    private readonly SetupState _state;
    private readonly TextBox _slots;
    private readonly Banner _result = new();

    public CharacterSlotsPage(SetupState state)
    {
        _state = state;
        _slots = Box(state.Settings.CharacterSlots.ToString(CultureInfo.InvariantCulture), null, false, 160);
        Children.Add(Labeled(Loc.T(Str.SetupWizardCharactersEachAccountCanHave), _slots, Loc.F(Str.SetupWizardAWholeNumberFromTo, CharacterSlotRules.Min, CharacterSlotRules.Max, CharacterSlotRules.Default, CharacterSlotRules.Max)));
        Children.Add(_result);
        _slots.TextChanged += (_, _) => { _result.Hide(); Mark(_slots, false); };
    }

    public override string Title => Loc.T(Str.SetupWizardCharacterSlots);

    public override string Subtitle => Loc.T(Str.SetupWizardAHostingChoiceHowMany);

    public override string StepName => Loc.T(Str.SetupWizardCharacterSlots);

    public override Task<bool> LeaveAsync()
    {
        if (!(int.TryParse(_slots.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && CharacterSlotRules.IsValid(count)))
        {
            Mark(_slots, true);
            _result.Show(BannerKind.Error, Loc.F(Str.SetupWizardIsNotANumberOf2, _slots.Text), Loc.F(Str.SetupWizardUseAWholeNumberFrom2, CharacterSlotRules.Min, CharacterSlotRules.Max));
            return Task.FromResult(false);
        }

        _state.Settings.CharacterSlots = count;
        return Task.FromResult(true);
    }
}

public sealed class DataPage : WizardPage
{
    private const double ProvisionShare = 8;
    private const double MigrationShare = 84;
    private const double AccountShare = 94;
    private static readonly TimeSpan TweenFrame = TimeSpan.FromMilliseconds(16);

    private readonly SetupState _state;
    private readonly ProgressBar _data = Bar();
    private readonly ProgressBar _migrate = Bar();
    private readonly TextBlock _dataLabel = new() { Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _migrateLabel = new() { Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _dataPercent = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
    private readonly TextBlock _migratePercent = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
    private readonly Banner _result = new();
    private readonly Button _retry = new() { Content = Loc.T(Str.SetupWizardTryAgain), Height = 22, MinHeight = 0, Padding = new Thickness(16, 0), VerticalContentAlignment = VerticalAlignment.Center, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Dictionary<ProgressBar, (double Target, TextBlock Percent)> _targets = [];
    private readonly DispatcherTimer _tween = new() { Interval = TweenFrame };
    private bool _running;
    private bool _done;

    public DataPage(SetupState state)
    {
        _state = state;
        Children.Add(Section(Loc.T(Str.SetupWizardGameDataFromYourClient), _data, _dataLabel, _dataPercent));
        Children.Add(Section(Loc.T(Str.SetupWizardDatabaseTables), _migrate, _migrateLabel, _migratePercent));
        Children.Add(_result);
        _retry.Classes.Add("secondary");
        _retry.Click += (_, _) => Begin();
        Children.Add(_retry);
        _dataLabel.Text = Loc.T(Str.SetupWizardWaiting);
        _migrateLabel.Text = Loc.T(Str.SetupWizardWaiting);
        _tween.Tick += (_, _) => StepTween();
    }

    public override string Title => Loc.T(Str.SetupWizardPreparingYourServer);

    public override string Subtitle => Loc.T(Str.SetupWizardTposeidonGeneratesTheGameData);

    public override string StepName => Loc.T(Str.SetupWizardGameData);

    public override bool CanContinue => _done;

    public override bool CanGoBack => !_running;

    public string AccountOutcome { get; private set; } = "";

    private static ProgressBar Bar() => new() { Minimum = 0, Maximum = 100, Height = 6, MinHeight = 0, Foreground = Tokens.Accent, Background = Tokens.Surface2, CornerRadius = new CornerRadius(3) };

    private static Border Section(string title, ProgressBar bar, TextBlock label, TextBlock percent)
    {
        var head = new DockPanel();
        DockPanel.SetDock(percent, Dock.Right);
        head.Children.Add(percent);
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(head);
        stack.Children.Add(bar);
        stack.Children.Add(label);
        return new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 14), Child = stack };
    }

    public override void Entered()
    {
        if (!_done && !_running)
        {
            Begin();
        }
    }

    private async void Begin()
    {
        _done = false;
        _retry.IsVisible = false;
        _result.Hide();
        SetNow(_data, _dataPercent, 0);
        SetNow(_migrate, _migratePercent, 0);
        _dataLabel.Text = Loc.T(Str.SetupWizardWaiting);
        _migrateLabel.Text = Loc.T(Str.SetupWizardWaiting);
        await RunAsync().ConfigureAwait(true);
    }

    private async Task RunAsync()
    {
        _running = true;
        RaiseState();
        var paths = _state.Paths;
        var settings = _state.Settings;
        try
        {
            var dataProgress = new Progress<StepProgress>(step =>
            {
                _dataLabel.Text = step.Message;
                MoveTo(_data, _dataPercent, (step.Step - 1) * 100.0 / step.Steps);
            });
            await Task.Run(() => ServerDataStep.Run(paths, settings, dataProgress)).ConfigureAwait(true);
            MoveTo(_data, _dataPercent, 100);
            _dataLabel.Text = Loc.T(Str.SetupWizardGameDataGenerated);

            _migrateLabel.Text = Loc.T(Str.SetupWizardCreatingTheDatabaseAndLogin);
            MoveTo(_migrate, _migratePercent, 2);
            var login = await DatabaseAdmin.ProvisionOwnLoginAsync(_state.AdminConnection, _state.DatabaseName, CancellationToken.None).ConfigureAwait(true);
            settings.Database.Connection = login.Connection;
            settings.Save(paths);
            MoveTo(_migrate, _migratePercent, ProvisionShare);

            var migrationProgress = new Progress<MigrationStep>(step =>
            {
                _migrateLabel.Text = Loc.F(Str.SetupWizardApplyingOf, step.Name, step.Index, step.Count);
                MoveTo(_migrate, _migratePercent, ProvisionShare + (MigrationShare - ProvisionShare) * step.Index / step.Count);
            });
            await DatabaseAdmin.ApplyMigrationsAsync(paths, settings.Database, migrationProgress, CancellationToken.None).ConfigureAwait(true);
            MoveTo(_migrate, _migratePercent, MigrationShare);

            _migrateLabel.Text = Loc.F(Str.SetupWizardCreatingTheAccount, _state.Account);
            var account = await Task.Run(() => DatabaseAdmin.EnsureAccount(settings.Database, _state.Account, _state.Password)).ConfigureAwait(true);
            MoveTo(_migrate, _migratePercent, AccountShare);
            AccountOutcome = account.Created ? Loc.F(Str.SetupWizardCreatedAccount, _state.Account) : Loc.F(Str.SetupWizardAccountAlreadyExistsKeptIts, _state.Account);
            var wanted = _state.PlayWith.Length == 0 ? _state.Account : _state.PlayWith;
            var playAccount = await Task.Run(() => PlayAccount.Choose(settings, new DatabaseAccountDirectory(settings.Database), wanted)).ConfigureAwait(true);
            AccountOutcome += Loc.F(Str.SetupWizardPlayLogsInWith2, playAccount);
            settings.Save(paths);

            MoveTo(_migrate, _migratePercent, 100);
            _migrateLabel.Text = Loc.T(Str.SetupWizardUpToDate);
            _result.Show(BannerKind.Success, Loc.T(Str.SetupWizardEverythingIsReady), Loc.F(Str.SetupWizardGameDataIsGeneratedAnd, AccountOutcome));
            _done = true;
        }
        catch (HostingException ex)
        {
            Failed(ex.Summary, ex.Hint);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Failed(Loc.T(Str.SetupWizardReadingTheClientOrWriting), ex.Message);
        }
        finally
        {
            _running = false;
            RaiseState();
        }
    }

    private void Failed(string title, string? detail)
    {
        _result.Show(BannerKind.Error, title, detail);
        _retry.IsVisible = true;
    }

    private void MoveTo(ProgressBar bar, TextBlock percent, double value)
    {
        if (Motion.Shared.Reduced)
        {
            SetNow(bar, percent, value);
            return;
        }

        _targets[bar] = (value, percent);
        _tween.Start();
    }

    private void SetNow(ProgressBar bar, TextBlock percent, double value)
    {
        _targets.Remove(bar);
        bar.Value = value;
        percent.Text = $"{value:0} %";
    }

    private void StepTween()
    {
        foreach (var (bar, (target, percent)) in _targets.ToList())
        {
            var next = bar.Value + (target - bar.Value) * 0.18;
            if (Math.Abs(target - next) < 0.4)
            {
                SetNow(bar, percent, target);
                continue;
            }

            bar.Value = next;
            percent.Text = $"{next:0} %";
        }

        if (_targets.Count == 0)
        {
            _tween.Stop();
        }
    }
}

public sealed class FinishPage : WizardPage
{
    private readonly SetupState _state;
    private readonly DataPage _data;
    private readonly StackPanel _summary = new() { Spacing = 8 };

    public FinishPage(SetupState state, DataPage data, Action<bool> finish, bool installer = false)
    {
        _state = state;
        _data = data;
        var badge = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = Tokens.SuccessTint, BorderBrush = Tokens.Success, BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, Child = Tokens.Glyphs(Glyph.Check, 24, Tokens.Success) };
        Children.Add(badge);
        Children.Add(new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 14), Child = _summary });
        if (installer)
        {
            AddInstallerEnd(finish);
            return;
        }

        var start = new Button { Content = Loc.T(Str.SetupWizardStartServers), Height = 34, MinHeight = 0, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
        start.Classes.Add("primary");
        start.Click += (_, _) => finish(true);
        var open = new Button { Content = Loc.T(Str.SetupWizardOpenPanel), Height = 34, MinHeight = 0, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center };
        open.Classes.Add("secondary");
        open.Click += (_, _) => finish(false);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(start);
        row.Children.Add(open);
        Children.Add(row);
        Children.Add(Note(Loc.F(Str.SetupWizardSettingsAreSavedInThey, _state.Paths.SettingsFile)));
    }

    public CheckBox StartAndOpen { get; } = new() { Content = Loc.T(Str.SetupWizardStartAndOpen), IsChecked = true };

    public Button FinishButton { get; } = new() { Content = Loc.T(Str.SetupWizardFinishButton), Height = 30, MinHeight = 0, Padding = new Thickness(26, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };

    private void AddInstallerEnd(Action<bool> finish)
    {
        FinishButton.Classes.Add("primary");
        FinishButton.Click += (_, _) => finish(StartAndOpen.IsChecked == true);
        Children.Add(StartAndOpen);
        Children.Add(FinishButton);
        Children.Add(Note(Loc.T(Str.SetupWizardFindItLater)));
        Children.Add(Note(Loc.F(Str.SetupWizardSettingsAreSavedInThey, _state.Paths.SettingsFile)));
    }

    public override string Title => Loc.T(Str.SetupWizardYouReAllSet);

    public override string Subtitle => Loc.T(Str.SetupWizardTposeidonIsReadyToRun);

    public override string StepName => Loc.T(Str.SetupWizardFinish);

    public override bool HidesFooter => true;

    public override void Entered()
    {
        var settings = _state.Settings;
        _summary.Children.Clear();
        Add(Loc.T(Str.PanelPagesGameClient), settings.ClientFolder);
        Add(Loc.T(Str.SetupWizardPlayers), settings.Network.Audience switch
        {
            PlayerAudience.Local => Loc.T(Str.SetupWizardOnlyThisComputer),
            PlayerAudience.Lan => Loc.F(Str.SetupWizardLocalNetwork, settings.Network.PublicAddress),
            _ => Loc.F(Str.SetupWizardInternet, settings.Network.PublicAddress),
        });
        Add(Loc.T(Str.SettingsPagesDatabase), Loc.F(Str.SetupWizardOn, _state.DatabaseName, _state.DatabaseServer));
        Add(Loc.T(Str.GmBlocksPageAccount), _data.AccountOutcome.Length > 0 ? _data.AccountOutcome : _state.Account);
        Add(Loc.T(Str.RatesTitle), ServerRatesPanel.Summary(new ServerRatesFile(ServerRatesFile.For(_state.Paths))));
        Add(Loc.T(Str.SetupWizardItemShop), settings.ShopCash == "balance" ? Loc.F(Str.SetupWizardBalanceToStart, settings.ShopStartingCash.ToString("N0", CultureInfo.InvariantCulture)) : Loc.T(settings.ShopCash == "free" ? Str.SetupWizardFree : Str.SetupWizardDisabled));
        Add(Loc.T(Str.SetupWizardGuildCoins), Loc.F(Str.SetupWizardForEachGuildGameWin, settings.GuildCoinsPerWin.ToString("N0", CultureInfo.InvariantCulture)));
        Add(Loc.T(Str.SetupWizardCharacterSlots), Loc.F(Str.SetupWizardForEachAccount, settings.CharacterSlots.ToString(CultureInfo.InvariantCulture)));
    }

    private void Add(string label, string value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*") };
        grid.Children.Add(new TextBlock { Text = label, Foreground = Tokens.TextSecondary });
        var v = new TextBlock { Text = value, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(v, value);
        Grid.SetColumn(v, 1);
        grid.Children.Add(v);
        _summary.Children.Add(grid);
    }
}

public sealed class SetupWindow : GameWindow
{
    private readonly SetupState _state;
    private readonly List<WizardPage> _pages = [];
    private readonly List<(Border Badge, GlyphView Check, TextBlock Number, TextBlock Label)> _stepViews = [];
    private readonly ContentControl _host = new();
    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _subtitle = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly Button _back = new() { Content = Loc.T(Str.LauncherWizardWindowBack), Height = 22, MinHeight = 0, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button _next = new() { Height = 32, MinHeight = 0, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
    private readonly Border _footer;
    private readonly Transitions _pageTransitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }, new ThicknessTransition { Property = MarginProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];
    private int _index = -1;
    private bool _moving;

    public SetupWindow(InstallPaths paths, bool installer = false)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Title = Loc.T(Str.SetupWizardTposeidonSetup);
        Width = 800;
        Height = 580;
        MinWidth = 720;
        MinHeight = 540;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        Icon = PanelAssets.WindowIcon();
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _state = new SetupState(paths, LoadExisting(paths));
        var data = new DataPage(_state);
        _pages.AddRange([new WelcomePage(_state), new ClientPage(_state), new PlayersPage(_state), new DatabasePage(_state), new PortsPage(_state), new AccountPage(_state), new RatesPage(_state), new CashPage(_state), new GuildCoinsPage(_state), new CharacterSlotsPage(_state), data, new FinishPage(_state, data, OnFinish, installer)]);
        foreach (var page in _pages)
        {
            page.StateChanged += UpdateFooter;
        }

        _back.Classes.Add("secondary");
        _next.Classes.Add("primary");
        _back.Click += (_, _) => { if (_index > 0 && _pages[_index].CanGoBack) Go(_index - 1); };
        _next.Click += async (_, _) => await NextAsync().ConfigureAwait(true);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);
        _footer = new Border { Padding = new Thickness(28, 12), BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 1, 0, 0), Background = Tokens.Surface1, Child = buttons };

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var head = new StackPanel { Margin = new Thickness(28, 22, 28, 12), Spacing = 4 };
        head.Children.Add(_title);
        head.Children.Add(_subtitle);
        right.Children.Add(head);
        var scroll = new ScrollViewer { Content = _host, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, ClipToBounds = true };
        Grid.SetRow(scroll, 1);
        right.Children.Add(scroll);
        Grid.SetRow(_footer, 2);
        right.Children.Add(_footer);

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("212,*") };
        root.Children.Add(BuildSidebar());
        Grid.SetColumn(right, 1);
        root.Children.Add(right);
        Content = root;

        Activated += (_, _) => Motion.Shared.SetFocused(true);
        Deactivated += (_, _) => Motion.Shared.SetFocused(false);
        Opened += (_, _) => Go(0, false);
        Closing += (_, e) => e.Cancel = _pages[Math.Max(0, _index)] is DataPage { CanGoBack: false };
    }

    public event Action<bool>? Completed;

    public IReadOnlyList<WizardPage> Pages => _pages;

    private static HostSettings LoadExisting(InstallPaths paths)
    {
        try
        {
            return HostSettings.Load(paths) ?? new HostSettings();
        }
        catch (HostingException ex)
        {
            LogHub.Write(LogHub.PanelSource, LogLevel.Warn, Loc.F(Str.SetupWizardSetupStartsFromTheDefaults, ex.Summary));
            return new HostSettings();
        }
    }

    private Border BuildSidebar()
    {
        var panel = new Avalonia.Controls.Panel { Background = Tokens.Surface1 };
        var stack = new StackPanel { Margin = new Thickness(20, 22, 12, 16), Spacing = 0 };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 0, 0, 22) };
        brand.Children.Add(new Image { Source = new Bitmap(AssetLoader.Open(PanelAssets.Uri("emblem-48.png"))), Width = 34, Height = 34 });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = Loc.T(Str.AskWindowTposeidon), FontWeight = FontWeight.SemiBold, FontSize = 15 });
        names.Children.Add(Tokens.Caption(Loc.T(Str.MiscPagesFirstTimeSetup)));
        brand.Children.Add(names);
        stack.Children.Add(brand);
        var number = 0;
        foreach (var page in _pages.Where(p => p.StepName is not null))
        {
            number++;
            var badge = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
            var num = new TextBlock { Text = number.ToString(CultureInfo.InvariantCulture), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
            var check = Tokens.Glyphs(Glyph.Check, 10, Tokens.OnAccent);
            check.IsVisible = false;
            var face = new Avalonia.Controls.Panel();
            face.Children.Add(num);
            face.Children.Add(check);
            badge.Child = face;
            var label = new TextBlock { Text = page.StepName, VerticalAlignment = VerticalAlignment.Center };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 0, 0, 14) };
            row.Children.Add(badge);
            row.Children.Add(label);
            stack.Children.Add(row);
            _stepViews.Add((badge, check, num, label));
        }

        panel.Children.Add(stack);
        return new Border { BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 0, 1, 0), Child = panel, ClipToBounds = true };
    }

    public void Go(int index, bool animate = true)
    {
        if (_index >= 0 && index != _index)
        {
            _pages[_index].Left();
        }

        var forward = index >= _index;
        _index = index;
        var page = _pages[index];
        _title.Text = page.Title;
        _subtitle.Text = page.Subtitle;
        RefreshSteps();
        UpdateFooter();
        if (animate && !Motion.Shared.Reduced)
        {
            _host.Transitions = null;
            _host.Opacity = 0;
            _host.Margin = new Thickness(forward ? 36 : -36, 0, forward ? -36 : 36, 0);
            _host.Content = page;
            Dispatcher.UIThread.Post(() =>
            {
                _host.Transitions = _pageTransitions;
                _host.Opacity = 1;
                _host.Margin = new Thickness(0);
            }, DispatcherPriority.Render);
        }
        else
        {
            _host.Transitions = null;
            _host.Opacity = 1;
            _host.Margin = new Thickness(0);
            _host.Content = page;
        }

        page.Entered();
    }

    private async Task NextAsync()
    {
        if (_moving || _index < 0 || _index >= _pages.Count - 1)
        {
            return;
        }

        _moving = true;
        _next.IsEnabled = false;
        try
        {
            if (await _pages[_index].LeaveAsync().ConfigureAwait(true))
            {
                Go(_index + 1);
            }
        }
        finally
        {
            _moving = false;
            UpdateFooter();
        }
    }

    private void RefreshSteps()
    {
        for (var i = 0; i < _stepViews.Count; i++)
        {
            var (badge, check, num, label) = _stepViews[i];
            var step = i + 1;
            var done = step < _index;
            var current = step == _index;
            badge.Background = done ? Tokens.Success : current ? Tokens.Accent : Brushes.Transparent;
            badge.BorderBrush = done ? Tokens.Success : current ? Tokens.Accent : Tokens.TextMuted;
            num.Foreground = done || current ? Tokens.OnAccent : Tokens.TextSecondary;
            num.IsVisible = !done;
            check.IsVisible = done;
            label.Foreground = current ? Tokens.TextPrimary : done ? Tokens.TextSecondary : Tokens.TextMuted;
            label.FontWeight = current ? FontWeight.SemiBold : FontWeight.Normal;
        }
    }

    private void UpdateFooter()
    {
        if (_index < 0)
        {
            return;
        }

        var page = _pages[_index];
        _footer.IsVisible = !page.HidesFooter;
        _back.IsVisible = _index > 0;
        _back.IsEnabled = page.CanGoBack;
        _next.Content = page.NextText;
        _next.IsEnabled = page.CanContinue && !_moving;
    }

    private void OnFinish(bool start)
    {
        Completed?.Invoke(start);
        Close();
    }
}
