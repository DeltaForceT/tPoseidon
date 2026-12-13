using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Npgsql;
using tPoseidon.Core.Data;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Updates;

namespace tPoseidon.Panel;

public sealed class DatabaseConnectionPage : WizardPage
{
    private readonly SetupState _state;
    private readonly TextBox _host;
    private readonly TextBox _port;
    private readonly TextBox _name;
    private readonly TextBox _login;
    private readonly TextBox _password;
    private readonly Banner _result = new();
    private readonly Button _test = new() { Content = Loc.T(Str.SettingsPagesTestConnection), Height = GameSkin.ControlHeight + 3, MinHeight = 0, Padding = new Thickness(16, 0), VerticalContentAlignment = VerticalAlignment.Center };

    public DatabaseConnectionPage(SetupState state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        var current = string.IsNullOrEmpty(state.Settings.Database.Connection)
            ? new NpgsqlConnectionStringBuilder { Host = "localhost", Port = 5432, Database = DatabaseSettings.DefaultDatabaseName, Username = DatabaseSettings.DefaultAppLogin }
            : new NpgsqlConnectionStringBuilder(state.Settings.Database.Connection);
        _host = Box(current.Host ?? "localhost");
        _port = Box(current.Port.ToString(CultureInfo.InvariantCulture), null, false, 90);
        _name = Box(current.Database ?? DatabaseSettings.DefaultDatabaseName);
        _login = Box(current.Username ?? DatabaseSettings.DefaultAppLogin);
        _password = Box(current.Password ?? string.Empty, Loc.T(Str.GmPlayersPagePassword), true);
        var server = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,90,12,*") };
        Put(server, Labeled(Loc.T(Str.SettingsPagesPostgresqlHost), _host), 0);
        Put(server, Labeled(Loc.T(Str.MainWindowPort), _port), 2);
        Put(server, Labeled(Loc.T(Str.SettingsPagesDatabaseName), _name), 4);
        Children.Add(server);
        var login = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        Put(login, Labeled(Loc.T(Str.SettingsPagesLogin), _login), 0);
        Put(login, Labeled(Loc.T(Str.GmPlayersPagePassword), _password), 2);
        Children.Add(login);
        _test.Classes.Add("secondary");
        _test.Click += async (_, _) => await TestAsync().ConfigureAwait(true);
        Children.Add(_test);
        Children.Add(_result);
        foreach (var box in new[] { _host, _port, _name, _login, _password })
        {
            box.TextChanged += (_, _) =>
            {
                _result.Hide();
                Mark(box, false);
            };
        }
    }

    public override string Title => Loc.T(Str.SettingsPagesDatabase);

    public override string Subtitle => Loc.F(Str.SettingsPagesThePostgresqlOrNewerDatabase, DatabaseAdmin.MinimumMajorVersion);

    public TextBox HostBox => _host;

    public TextBox PortBox => _port;

    public TextBox NameBox => _name;

    public TextBox LoginBox => _login;

    public TextBox PasswordBox => _password;

    public Banner Result => _result;

    public string? Build(out string connection)
    {
        connection = string.Empty;
        if ((_host.Text ?? string.Empty).Trim().Length == 0)
        {
            Mark(_host, true);
            return Loc.T(Str.SettingsPagesEnterThePostgresqlHost);
        }

        if (!int.TryParse(_port.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        {
            Mark(_port, true);
            return Loc.F(Str.SettingsPagesIsNotAValidPort, _port.Text);
        }

        if ((_name.Text ?? string.Empty).Trim().Length == 0)
        {
            Mark(_name, true);
            return Loc.T(Str.SettingsPagesEnterTheDatabaseName);
        }

        if ((_login.Text ?? string.Empty).Trim().Length == 0)
        {
            Mark(_login, true);
            return Loc.T(Str.SettingsPagesEnterTheLogin);
        }

        var builder = new NpgsqlConnectionStringBuilder(_state.Settings.Database.Connection.Length == 0 ? null : _state.Settings.Database.Connection)
        {
            Host = _host.Text!.Trim(),
            Port = port,
            Database = _name.Text!.Trim(),
            Username = _login.Text!.Trim(),
            Password = _password.Text ?? string.Empty,
        };
        connection = builder.ConnectionString;
        return null;
    }

    public async Task<bool> TestAsync()
    {
        if (Build(out var connection) is { } problem)
        {
            _result.Show(BannerKind.Error, problem);
            return false;
        }

        _test.IsEnabled = false;
        _result.Show(BannerKind.Info, Loc.T(Str.SettingsPagesConnecting));
        try
        {
            var version = await DatabaseAdmin.ProbeAsync(connection, CancellationToken.None).ConfigureAwait(true);
            _result.Show(BannerKind.Success, Loc.F(Str.SettingsPagesConnectedToPostgresql, version.Major, version.Minor));
            return true;
        }
        catch (DatabaseException ex)
        {
            _result.Show(BannerKind.Error, ex.Summary, ex.Hint);
            return false;
        }
        catch (HostingException ex)
        {
            _result.Show(BannerKind.Error, ex.Summary, ex.Hint);
            return false;
        }
        finally
        {
            _test.IsEnabled = true;
        }
    }

    public override async Task<bool> LeaveAsync()
    {
        if (Build(out var connection) is { } problem)
        {
            _result.Show(BannerKind.Error, problem);
            return false;
        }

        if (!await TestAsync().ConfigureAwait(true))
        {
            return false;
        }

        _state.Settings.Database.Connection = connection;
        return true;
    }

    private static void Put(Grid grid, Control control, int column)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}

public sealed class SettingsForm : StackPanel, IPageLifecycle
{
    private readonly PanelHost _host;
    private readonly SetupState _state;
    private readonly List<WizardPage> _pages = [];
    private readonly bool _needsStopped;
    private readonly string _saved;
    private readonly Banner _result = new();
    private readonly Button _save = new() { Content = Loc.T(Str.ChannelMaintenancePageSave), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Padding = new Thickness(20, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Bold };
    private readonly TextBlock _stopFirst = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, IsVisible = false };

    public SettingsForm(PanelHost host, Func<SetupState, IEnumerable<WizardPage>> pages, bool needsStopped = false, string? saved = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        ArgumentNullException.ThrowIfNull(pages);
        _state = new SetupState(host.Paths, HostSettings.Load(host.Paths) ?? new HostSettings());
        _needsStopped = needsStopped;
        _saved = saved ?? Loc.T(Str.SettingsPagesSaved);
        Spacing = 12;
        foreach (var page in pages(_state))
        {
            _pages.Add(page);
            page.Margin = new Thickness(0);
            var stack = new StackPanel { Spacing = 6 };
            stack.Children.Add(new TextBlock { Text = page.Title, FontWeight = FontWeight.Bold });
            stack.Children.Add(new TextBlock { Text = page.Subtitle, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap });
            stack.Children.Add(page);
            Children.Add(new Border
            {
                Background = Tokens.Surface1,
                BorderBrush = Tokens.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(14, 10, 14, 10),
                Child = stack,
            });
        }

        _save.Classes.Add("primary");
        _save.Click += async (_, _) => await SaveAsync().ConfigureAwait(true);
        _stopFirst.Text = Loc.T(Str.SettingsPagesStopTheServersBeforeYou);
        Children.Add(_stopFirst);
        Children.Add(_result);
        Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = _save });
    }

    public SetupState State => _state;

    public IReadOnlyList<WizardPage> Pages => _pages;

    public Banner Result => _result;

    public Button SaveButton => _save;

    public Task ShownAsync()
    {
        var blocked = _needsStopped && _host.AnyServerRunning();
        _stopFirst.IsVisible = blocked;
        _save.IsEnabled = !blocked;
        foreach (var page in _pages)
        {
            page.Entered();
        }

        return Task.CompletedTask;
    }

    public async Task<bool> SaveAsync()
    {
        if (_needsStopped && _host.AnyServerRunning())
        {
            _stopFirst.IsVisible = true;
            _save.IsEnabled = false;
            return false;
        }

        foreach (var page in _pages)
        {
            if (!await page.LeaveAsync().ConfigureAwait(true))
            {
                _result.Hide();
                return false;
            }
        }

        try
        {
            _state.Settings.Save(_host.Paths);
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException)
        {
            _result.Show(BannerKind.Error, Loc.T(Str.SettingsPagesTheSettingsCouldNotBe), ex.Message);
            return false;
        }

        LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.SettingsPagesSettingsSaved, _host.Paths.SettingsFile));
        _host.Reload();
        _result.Show(BannerKind.Success, _saved);
        return true;
    }
}

public sealed class UpdatesSettingsPage : StackPanel
{
    private static string[] ModeLabels =>
    [
        Loc.T(Str.SettingsPagesTellMeWhenAnUpdate),
        Loc.T(Str.SettingsPagesTellMeAndLetMe),
        Loc.T(Str.SettingsPagesInstallItByItselfAt),
    ];

    private static string[] ChannelLabels => [Loc.T(Str.SettingsPagesStableReleasesOnly), Loc.T(Str.SettingsPagesBetaReleasesToo)];

    private readonly PanelHost _host;
    private readonly PanelTools _tools;
    private readonly ComboBox _mode = Combo(480, ModeLabels);
    private readonly ComboBox _hour = Combo(120, Enumerable.Range(0, 24).Select(hour => $"{hour:00}:00"));
    private readonly ComboBox _channel = Combo(260, ChannelLabels);
    private readonly TextBox _countdown;
    private readonly CheckBox _notice = new() { Content = Loc.T(Str.SettingsPagesSendTheCountdownNoticeAs) };
    private readonly TextBlock _noticeState = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly Banner _result = new();
    private readonly Button _save = new() { Content = Loc.T(Str.ChannelMaintenancePageSave), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Padding = new Thickness(20, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Bold };
    private readonly Button _check = new() { Content = Loc.T(Str.SettingsPagesCheckNow), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Padding = new Thickness(14, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Control _hourRow;

    public UpdatesSettingsPage(PanelHost host, PanelTools tools)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        var current = host.Settings?.Updates ?? new UpdateSettings();
        Spacing = 10;
        _mode.SelectedIndex = (int)current.Mode;
        _hour.SelectedIndex = current.AutomaticHour;
        _channel.SelectedIndex = (int)current.Channel;
        _countdown = WizardPage.Box(current.CountdownMinutes.ToString(CultureInfo.InvariantCulture), null, false, 100);
        _notice.IsChecked = current.CanSendNotice;
        _hourRow = Row(Loc.T(Str.SettingsPagesHour), _hour);
        _mode.SelectionChanged += (_, _) => _hourRow.IsVisible = _mode.SelectedIndex == (int)UpdateMode.Automatic;
        _hourRow.IsVisible = _mode.SelectedIndex == (int)UpdateMode.Automatic;
        _save.Classes.Add("primary");
        _save.Click += async (_, _) => await SaveAsync().ConfigureAwait(true);
        _check.Classes.Add("secondary");
        _check.Click += async (_, _) => await _host.Updater.CheckAsync(manual: true).ConfigureAwait(true);
        Children.Add(Note(Loc.T(Str.SettingsPagesEveryUpdateIsCheckedAgainst)));
        Children.Add(Row(Loc.T(Str.SettingsPagesHow), _mode));
        Children.Add(_hourRow);
        Children.Add(Row(Loc.T(Str.SettingsPagesChannel), _channel));
        Children.Add(Note(Loc.T(Str.SettingsPagesBeforeTheServersStopPlayers)));
        Children.Add(Row(Loc.T(Str.GmBlocksPageMinutes), _countdown));
        Children.Add(_notice);
        Children.Add(_noticeState);
        Children.Add(_result);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_save);
        buttons.Children.Add(_check);
        Children.Add(buttons);
        _tools.GmChanged += ShowNoticeState;
        DetachedFromVisualTree += (_, _) => _tools.GmChanged -= ShowNoticeState;
        ShowNoticeState();
    }

    public ComboBox Mode => _mode;

    public ComboBox Hour => _hour;

    public ComboBox Channel => _channel;

    public TextBox Countdown => _countdown;

    public CheckBox NoticeBox => _notice;

    public Banner Result => _result;

    public Button SaveButton => _save;

    public async Task<bool> SaveAsync()
    {
        var existing = _host.Settings?.Updates ?? new UpdateSettings();
        var value = new UpdateSettings
        {
            Mode = (UpdateMode)Math.Max(0, _mode.SelectedIndex),
            AutomaticHour = Math.Max(0, _hour.SelectedIndex),
            Channel = (ReleaseChannel)Math.Max(0, _channel.SelectedIndex),
            NoticeCharacter = existing.NoticeCharacter,
            NoticePassword = existing.NoticePassword,
            FeedUrl = existing.FeedUrl,
        };
        if (!int.TryParse(_countdown.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
        {
            WizardPage.Mark(_countdown, true);
            _result.Show(BannerKind.Error, Loc.F(Str.SettingsPagesIsNotANumberOf, _countdown.Text));
            return false;
        }

        value.CountdownMinutes = minutes;
        if (_notice.IsChecked == true)
        {
            if (_tools.Gm.Login is { } login)
            {
                value.NoticeCharacter = login.Character;
                value.NoticePassword = login.Password;
            }
            else if (!existing.CanSendNotice)
            {
                _result.Show(BannerKind.Error, Loc.T(Str.SettingsPagesConnectAGmFirst), Loc.T(Str.SettingsPagesUseTheGmLinkIn));
                return false;
            }
        }
        else
        {
            value.NoticeCharacter = string.Empty;
            value.NoticePassword = string.Empty;
        }

        if (value.Problems() is { Count: > 0 } problems)
        {
            WizardPage.Mark(_countdown, true);
            _result.Show(BannerKind.Error, problems[0]);
            return false;
        }

        WizardPage.Mark(_countdown, false);
        if (!await _host.SaveUpdateSettingsAsync(value).ConfigureAwait(true))
        {
            _result.Show(BannerKind.Error, Loc.T(Str.SettingsPagesTheUpdateSettingsCouldNot));
            return false;
        }

        _result.Show(BannerKind.Success, Loc.T(Str.PanelHostUpdateSettingsSaved));
        ShowNoticeState();
        return true;
    }

    private void ShowNoticeState()
    {
        var current = _host.Settings?.Updates;
        _noticeState.Text = current is { CanSendNotice: true }
            ? Loc.F(Str.SettingsPagesNoticeLoginSaved, current.NoticeCharacter)
            : _tools.Gm.Link.Connected ? Loc.F(Str.SettingsPagesNoNoticeLoginSavedYet, _tools.Gm.GameMaster) : Loc.T(Str.SettingsPagesNoNoticeLoginSavedConnect);
    }

    private static ComboBox Combo(double width, IEnumerable<string> items) =>
        new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = width, FontSize = Tokens.FontSizeBody, ItemsSource = items.ToList() };

    private static TextBlock Note(string text) =>
        new() { Text = text, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };

    private static StackPanel Row(string label, Control control)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(new TextBlock { Text = label, Width = 80, VerticalAlignment = VerticalAlignment.Center, Foreground = Tokens.TextSecondary });
        row.Children.Add(control);
        return row;
    }
}
