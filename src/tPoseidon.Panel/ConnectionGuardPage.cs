using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Security;

namespace tPoseidon.Panel;

public sealed class ConnectionGuardPage : StackPanel, IPageLifecycle
{
    private static (string Label, TimeSpan? Length)[] BanLengths =>
    [
        (Loc.T(Str.ConnectionGuardPageForHour), TimeSpan.FromHours(1)),
        (Loc.T(Str.ConnectionGuardPageForDay), TimeSpan.FromDays(1)),
        (Loc.T(Str.ConnectionGuardPageForWeek), TimeSpan.FromDays(7)),
        (Loc.T(Str.ConnectionGuardPageUntilUnbanned), null),
    ];

    private static (string Key, string Label)[] Counters =>
    [
        ("refusedBanned", Loc.T(Str.ConnectionGuardPageBanned)),
        ("refusedAddressRate", Loc.T(Str.ConnectionGuardPageRate)),
        ("refusedAddressLimit", Loc.T(Str.ConnectionGuardPagePerAddress)),
        ("refusedServerFull", Loc.T(Str.ConnectionGuardPageFull)),
        ("handshakeTimeouts", Loc.T(Str.ConnectionGuardPageSilent)),
        ("loginTimeouts", Loc.T(Str.ConnectionGuardPageNoLogin)),
        ("partialFrames", Loc.T(Str.ConnectionGuardPagePartialFrames)),
        ("oversizedFrames", Loc.T(Str.ConnectionGuardPageOversized)),
        ("malformedFrames", Loc.T(Str.ConnectionGuardPageMalformed)),
        ("packetFloods", Loc.T(Str.ConnectionGuardPageFloods)),
        ("loginFailures", Loc.T(Str.ConnectionGuardPageFailedLogins)),
        ("lockouts", Loc.T(Str.ConnectionGuardPageLockouts)),
        ("bans", Loc.T(Str.ConnectionGuardPageAutoBans)),
        ("requestsRefused", Loc.T(Str.ConnectionGuardPageWebRequestsRefused)),
    ];

    private readonly InstallPaths _paths;
    private readonly StackPanel _servers = new() { Spacing = 2 };
    private readonly StackPanel _blocked = new() { Spacing = 2 };
    private readonly StackPanel _incidents = new() { Spacing = 1 };
    private readonly TextBlock _allowed = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _address = new() { Watermark = Loc.T(Str.ConnectionGuardPageAddressOrRangeLikeOr), Width = 300, Height = 22, MinHeight = 0, Padding = new Thickness(6, 1), VerticalContentAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeBody };
    private readonly ComboBox _length = new() { Height = 26, MinHeight = 0, Width = 130, FontSize = Tokens.FontSizeBody, ItemsSource = BanLengths.Select(length => length.Label).ToList(), SelectedIndex = 0 };
    private readonly TextBlock _flash = Tokens.Caption();
    private readonly TextBlock _folder = Tokens.Caption();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _refreshing;

    public ConnectionGuardPage(InstallPaths paths)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        Spacing = 6;
        Children.Add(Heading(Loc.T(Str.BubbleModelServers)));
        Children.Add(_servers);
        Children.Add(Heading(Loc.T(Str.ConnectionGuardPageBlockedAddresses)));
        Children.Add(BuildBanRow());
        Children.Add(_blocked);
        Children.Add(Heading(Loc.T(Str.ConnectionGuardPageAlwaysAllowed)));
        Children.Add(_allowed);
        Children.Add(Heading(Loc.T(Str.ConnectionGuardPageRecentIncidents)));
        Children.Add(_incidents);
        Children.Add(_folder);
        Children.Add(_flash);
        _timer.Tick += async (_, _) => await RefreshAsync().ConfigureAwait(true);
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    public async Task ShownAsync() => await RefreshAsync().ConfigureAwait(true);

    private static TextBlock Heading(string text) =>
        new() { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) };

    private StackPanel BuildBanRow()
    {
        var ban = Tokens.ToolbarButton(Glyph.Shield, Loc.T(Str.ConnectionGuardPageBan), Loc.T(Str.ConnectionGuardPageBlockThisAddressOnEvery));
        ban.Classes.Add("secondary");
        ban.Click += async (_, _) => await BanAsync().ConfigureAwait(true);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 4) };
        row.Children.Add(_address);
        row.Children.Add(_length);
        row.Children.Add(ban);
        return row;
    }

    public async Task RefreshAsync()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            var overview = await Task.Run(() => SecurityState.Read(_paths, DateTimeOffset.UtcNow)).ConfigureAwait(true);
            Show(overview);
        }
        catch (HostingException ex)
        {
            Flash(ex.Summary, Tokens.Danger);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void Show(SecurityOverview overview)
    {
        _folder.Text = overview.Folder;
        _servers.Children.Clear();
        if (overview.Servers.Count == 0)
        {
            _servers.Children.Add(Tokens.Caption(Loc.T(Str.ConnectionGuardPageNoServerHasReportedYet)));
        }

        foreach (var server in overview.Servers)
        {
            _servers.Children.Add(ServerRow(server));
        }

        _blocked.Children.Clear();
        if (overview.Blocked.Count == 0)
        {
            _blocked.Children.Add(Tokens.Caption(Loc.T(Str.ConnectionGuardPageNothingIsBlocked)));
        }

        foreach (var blocked in overview.Blocked.OrderBy(b => b.Until ?? DateTimeOffset.MaxValue))
        {
            _blocked.Children.Add(BlockedRow(blocked));
        }

        _allowed.Text = Loc.F(Str.ConnectionGuardPageLoopback, string.Concat(overview.Trusted.Select(text => Loc.F(Str.ConnectionGuardPageSettings, text))), string.Concat(overview.Allowed.Select(entry => ", " + entry.Address)));

        _incidents.Children.Clear();
        if (overview.Incidents.Count == 0)
        {
            _incidents.Children.Add(Tokens.Caption(Loc.T(Str.ConnectionGuardPageNoIncidents)));
        }

        foreach (var incident in overview.Incidents)
        {
            _incidents.Children.Add(new TextBlock
            {
                Text = $"{incident.At.ToLocalTime():HH:mm:ss}  {incident.Server}  {incident.Address}  {incident.Kind}: {incident.Detail}",
                FontFamily = Tokens.MonoFont,
                FontSize = 11.5,
                Foreground = incident.Kind == "ban" ? Tokens.Warning : Tokens.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
            });
        }
    }

    private static Grid ServerRow(GuardServer server)
    {
        var snapshot = server.Snapshot;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,200,*") };
        var name = new TextBlock { Text = snapshot.Server, FontWeight = FontWeight.SemiBold };
        var state = new TextBlock
        {
            Text = server.Running
                ? Loc.F(Str.ConnectionGuardPageConnectedLoggingIn, snapshot.Connections, snapshot.Pending)
                : Loc.T(Str.ConnectionGuardPageNotRunning),
            Foreground = server.Running ? Tokens.TextPrimary : Tokens.TextMuted,
        };
        var counts = Counters
            .Where(counter => snapshot.Counters.GetValueOrDefault(counter.Key) > 0)
            .Select(counter => string.Create(CultureInfo.InvariantCulture, $"{counter.Label} {snapshot.Counters[counter.Key]}"))
            .ToList();
        var detail = Tokens.Caption(counts.Count == 0 ? Loc.T(Str.ConnectionGuardPageNothingRefused) : string.Join(" · ", counts));
        detail.TextWrapping = TextWrapping.Wrap;
        Grid.SetColumn(state, 1);
        Grid.SetColumn(detail, 2);
        grid.Children.Add(name);
        grid.Children.Add(state);
        grid.Children.Add(detail);
        return grid;
    }

    private Border BlockedRow(BlockedAddress blocked)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("170,*,Auto") };
        var address = new TextBlock { Text = blocked.Address, FontFamily = Tokens.MonoFont, VerticalAlignment = VerticalAlignment.Center };
        var until = blocked.Until is { } end ? Loc.F(Str.ConnectionGuardPageUntilYyyyMmDdHh, end.ToLocalTime()) : Loc.T(Str.ConnectionGuardPageUntilUnbanned);
        var source = blocked.Manual ? Loc.T(Str.ConnectionGuardPageManual) : Loc.F(Str.ConnectionGuardPageAutomatic, string.Join(", ", blocked.Servers));
        var reason = string.IsNullOrWhiteSpace(blocked.Reason) ? "" : " · " + blocked.Reason;
        var detail = Tokens.Caption($"{until} · {source}{reason}");
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        var unban = new Button { Content = Loc.T(Str.ConnectionGuardPageUnban), Height = 24, MinHeight = 0, Padding = new Thickness(10, 0), VerticalContentAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary };
        unban.Classes.Add("secondary");
        unban.Click += async (_, _) => await UnbanAsync(blocked.Address).ConfigureAwait(true);
        Grid.SetColumn(detail, 1);
        Grid.SetColumn(unban, 2);
        grid.Children.Add(address);
        grid.Children.Add(detail);
        grid.Children.Add(unban);
        return new Border { Background = Tokens.Surface1, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4), Child = grid };
    }

    private async Task BanAsync()
    {
        var text = _address.Text?.Trim() ?? "";
        var length = BanLengths[Math.Max(0, _length.SelectedIndex)].Length;
        try
        {
            var ban = await Task.Run(() => SecurityState.Ban(_paths, text, length, Loc.T(Str.ConnectionGuardPageControlPanel), DateTimeOffset.UtcNow)).ConfigureAwait(true);
            _address.Text = "";
            Flash(Loc.F(Str.ConnectionGuardPageBanned, ban.Address), Tokens.Success);
        }
        catch (HostingException ex)
        {
            Flash(ex.Summary, Tokens.Danger);
        }

        await RefreshAsync().ConfigureAwait(true);
    }

    private async Task UnbanAsync(string address)
    {
        try
        {
            await Task.Run(() => SecurityState.Unban(_paths, address, DateTimeOffset.UtcNow)).ConfigureAwait(true);
            Flash(Loc.F(Str.ConnectionGuardPageUnbanned, address), Tokens.Success);
        }
        catch (HostingException ex)
        {
            Flash(ex.Summary, Tokens.Danger);
        }

        await RefreshAsync().ConfigureAwait(true);
    }

    private void Flash(string text, IBrush brush)
    {
        _flash.Text = text;
        _flash.Foreground = brush;
        DispatcherTimer.RunOnce(() => _flash.Text = "", TimeSpan.FromSeconds(4));
    }
}
