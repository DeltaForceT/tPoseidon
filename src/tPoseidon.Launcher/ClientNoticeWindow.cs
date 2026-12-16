using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.LauncherKit;
using tPoseidon.Ui;

namespace tPoseidon.Launcher;

public sealed class ClientNoticeWindow : Window
{
    private readonly NoticeAcceptance _acceptance;
    private readonly Action _next;
    private readonly ClientNoticeView _notice = new(190, 130);
    private readonly Button _continue = new() { Content = Loc.T(LauncherStr.LauncherNoticeWindowContinue), Padding = new Thickness(22, 6), IsEnabled = false };
    private readonly Button _quit = new() { Content = Loc.T(LauncherStr.LauncherNoticeWindowQuit), Padding = new Thickness(22, 6) };

    public ClientNoticeWindow(NoticeAcceptance acceptance, Action next)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        ArgumentNullException.ThrowIfNull(next);
        _acceptance = acceptance;
        _next = next;
        Title = Loc.T(UiStr.UiClientNoticeTitle);
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Tokens.UiFont;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        _continue.Classes.Add("primary");
        _quit.Classes.Add("secondary");
        _notice.AcceptedChanged += () => _continue.IsEnabled = _notice.Accepted;
        _continue.Click += (_, _) => Proceed();
        _quit.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_continue);
        buttons.Children.Add(_quit);
        var body = new StackPanel { Margin = new Thickness(24, 20), Spacing = 12 };
        body.Children.Add(new TextBlock { Text = Loc.T(UiStr.UiClientNoticeTitle), FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = Loc.T(UiStr.UiClientNoticeIntro), Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(_notice);
        body.Children.Add(buttons);
        Content = body;
    }

    public ClientNoticeView Notice => _notice;

    public Button ContinueButton => _continue;

    private void Proceed()
    {
        if (!_notice.Accepted)
        {
            return;
        }

        _acceptance.Accept();
        _next();
        Close();
    }
}
