using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public static class GmLinkText
{
    public static string Status(GmModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Link.Connected ? Loc.F(Str.GmLinkViewsGmConnectedAs, model.GameMaster) : Loc.T(Str.GmLinkViewsGmNotConnected);
    }
}

public sealed class GmConnectWindow : GameWindow
{
    private readonly GmModel _model;
    private readonly TextBox _character = GmKit.Box(Loc.T(Str.GmLinkViewsGmCharacter), 220);
    private readonly TextBox _password = new() { Watermark = Loc.T(Str.GmLinkViewsAccountPassword), PasswordChar = '●', Width = 220, Height = 24, MinHeight = 0, Padding = new Thickness(6, 2), VerticalContentAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeBody };
    private readonly Button _connect = GmKit.Plain(Loc.T(Str.GmLinkViewsConnect), primary: true);
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Danger, IsVisible = false };

    public GmConnectWindow(GmModel model, string? character = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Title = Loc.T(Str.GmLinkViewsConnectAGm);
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = PanelAssets.WindowIcon();
        _character.Text = character ?? model.GameMaster ?? string.Empty;
        _connect.Click += async (_, _) => await ConnectAsync().ConfigureAwait(true);
        _password.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                await ConnectAsync().ConfigureAwait(true);
            }
        };
        var cancel = GmKit.Plain(Loc.T(Str.AskWindowCancel));
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_connect);
        var body = new StackPanel { Margin = new Thickness(16, 12, 16, 12), Spacing = 6 };
        body.Children.Add(new TextBlock { Text = Loc.T(Str.GmLinkViewsOneGmLinkServesPlayers), Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(GmKit.Field(Loc.T(Str.GmLinkViewsGmCharacter), _character));
        body.Children.Add(GmKit.Field(Loc.T(Str.GmLinkViewsAccountPassword), _password));
        body.Children.Add(_message);
        body.Children.Add(buttons);
        Content = body;
        Opened += (_, _) => (_character.Text is { Length: > 0 } ? _password : _character).Focus();
    }

    public TextBox Character => _character;

    public TextBox Password => _password;

    public Button ConnectButton => _connect;

    public async Task ConnectAsync()
    {
        _message.IsVisible = false;
        await _model.ConnectAsync(_character.Text ?? string.Empty, _password.Text ?? string.Empty).ConfigureAwait(true);
        if (_model.Link.Connected)
        {
            _password.Text = string.Empty;
            Close();
            return;
        }

        _message.Text = _model.Link.Message;
        _message.IsVisible = true;
    }
}

public sealed class GmLinkLine : DockPanel
{
    private readonly GmModel _model;
    private readonly Action<string?> _connect;
    private readonly Border _dot = new() { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _action = new() { Height = 19, MinHeight = 0, Padding = new Thickness(8, 0), FontSize = Tokens.FontSizeCaption, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock _last = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis };

    public GmLinkLine(GmModel model, Action<string?> connect)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _connect = connect ?? throw new ArgumentNullException(nameof(connect));
        _action.Click += (_, _) =>
        {
            if (_model.Link.Connected)
            {
                _model.Disconnect();
            }
            else
            {
                _connect(null);
            }
        };
        DockPanel.SetDock(_last, Dock.Right);
        Children.Add(_last);
        Children.Add(_dot);
        DockPanel.SetDock(_dot, Dock.Left);
        DockPanel.SetDock(_action, Dock.Right);
        Children.Add(_action);
        Children.Add(_text);
        Refresh();
    }

    public TextBlock Text => _text;

    public Button Action => _action;

    public void Refresh()
    {
        var link = _model.Link;
        _dot.Background = link.Status switch
        {
            GmLinkStatus.Connected => Tokens.Success,
            GmLinkStatus.NotConnected => Tokens.TextMuted,
            _ => Tokens.Danger,
        };
        _text.Text = link.Connected ? GmLinkText.Status(_model) : link.Status == GmLinkStatus.NotConnected ? Loc.T(Str.GmLinkViewsGmNotConnectedConnectA) : Loc.F(Str.GmLinkViewsGm, link.Message);
        _text.Foreground = link.Connected ? Tokens.TextPrimary : link.Status == GmLinkStatus.NotConnected ? Tokens.TextSecondary : Tokens.Danger;
        _action.Content = link.Connected ? Loc.T(Str.GmLinkViewsDisconnect) : Loc.T(Str.GmLinkViewsConnect);
        _action.IsEnabled = link.Status != GmLinkStatus.NotSetUp && !_model.Busy;
        _last.Text = _model.Busy ? Loc.F(Str.GmLinkViewsRunning, _model.Running) : _model.History.Count > 0 ? Loc.F(Str.GmLinkViewsLastResult, _model.History[0].Title) : string.Empty;
    }
}

public sealed class GmResultsPane : Border
{
    private readonly GmModel _model;
    private readonly StackPanel _results = new() { Spacing = 4 };

    public GmResultsPane(GmModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        var heading = new DockPanel { Margin = new Thickness(12, 6, 12, 4) };
        var clear = Tokens.IconButton(Glyph.Clear, Loc.T(Str.GmLinkViewsClearTheResults));
        clear.Click += (_, _) => _model.ClearHistory();
        DockPanel.SetDock(clear, Dock.Right);
        heading.Children.Add(clear);
        heading.Children.Add(new TextBlock { Text = Loc.T(Str.GmLinkViewsResults), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var dock = new DockPanel();
        DockPanel.SetDock(heading, Dock.Top);
        dock.Children.Add(heading);
        dock.Children.Add(new ScrollViewer { Content = _results, Margin = new Thickness(12, 0, 12, 8) });
        Background = Tokens.Surface1;
        Child = dock;
        Refresh();
    }

    public IReadOnlyList<Control> Entries => _results.Children;

    public void Refresh()
    {
        var history = _model.History;
        if (_results.Children.Count == history.Count && (history.Count == 0 || ReferenceEquals(_results.Children[0].Tag, history[0])))
        {
            return;
        }

        _results.Children.Clear();
        for (var i = 0; i < history.Count; i++)
        {
            _results.Children.Add(Entry(history[i], i == 0));
        }
    }

    private static Border Entry(GmEntry entry, bool latest)
    {
        var (glyph, brush, tint) = entry.Kind switch
        {
            GmEntryKind.Done => (Glyph.Check, Tokens.Success, Tokens.SuccessTint),
            GmEntryKind.Refused => (Glyph.Warn, Tokens.Warning, Tokens.WarningTint),
            _ => (Glyph.Error, Tokens.Danger, Tokens.DangerTint),
        };
        var head = new DockPanel();
        var icon = Tokens.Glyphs(glyph, 12, brush);
        icon.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(icon, Dock.Left);
        head.Children.Add(icon);
        var time = Tokens.Caption($"{entry.At:HH:mm:ss}");
        DockPanel.SetDock(time, Dock.Right);
        head.Children.Add(time);
        head.Children.Add(new TextBlock { Text = entry.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(head);
        stack.Children.Add(new SelectableTextBlock
        {
            Text = string.Join(Environment.NewLine, entry.Lines),
            FontFamily = Tokens.MonoFont,
            FontSize = 11.5,
            Foreground = entry.Kind == GmEntryKind.Done ? Tokens.TextPrimary : brush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(20, 0, 0, 0),
        });
        return new Border
        {
            Tag = entry,
            Background = latest ? tint : Tokens.Surface0,
            BorderBrush = latest ? brush : Tokens.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(10, 6),
            Child = stack,
        };
    }
}
