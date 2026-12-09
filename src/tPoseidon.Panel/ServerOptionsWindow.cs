using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed class ServerOptionsWindow : Window
{
    private readonly ServerRatesFile _file;
    private readonly Func<bool> _serversRunning;
    private readonly CheckBox _jumpUp = new() { Content = "Jump Up: GM Adler stands in Megalopolis Square" };
    private readonly TextBox _bankCap = GmKit.Box("0 for the original limit", 220);
    private readonly TextBlock _problem = new() { Foreground = Tokens.Danger, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _result = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _save = new() { Content = "Save", Height = 32, MinHeight = 0, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };

    public ServerOptionsWindow(PanelHost host)
        : this(new ServerRatesFile(ServerRatesFile.For((host ?? throw new ArgumentNullException(nameof(host))).Paths)), host.AnyServerRunning)
    {
    }

    public ServerOptionsWindow(ServerRatesFile file, Func<bool> serversRunning)
    {
        _file = file ?? throw new ArgumentNullException(nameof(file));
        _serversRunning = serversRunning ?? throw new ArgumentNullException(nameof(serversRunning));
        Title = "Server options";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        Icon = PanelAssets.WindowIcon();
        _save.Classes.Add("primary");
        _save.Click += (_, _) => Save();
        var cancel = new Button { Content = "Close", Height = 32, MinHeight = 0, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center };
        cancel.Classes.Add("flat");
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_save);

        var body = new StackPanel { Margin = new Thickness(22, 18, 22, 16), Spacing = 8 };
        body.Children.Add(new TextBlock { Text = "Options of the game servers", FontSize = 15, FontWeight = FontWeight.SemiBold });
        body.Children.Add(Describe("Saved in the server_rates.json file of the server data folder. Every other setting in that file is kept."));
        body.Children.Add(_jumpUp);
        body.Children.Add(Describe("GM Adler raises a character to the level and TM level of the JumpingChrInfo table once per account and mails the reward items. The rules and the rewards are tables of the game data. Off by default: the Korean version has the tables but never placed the NPC. The game servers read this when they start."));
        body.Children.Add(new TextBlock { Text = "Most galder a bank can hold", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
        body.Children.Add(_bankCap);
        body.Children.Add(Describe($"0 means the original limit of {ServerRatesFile.OriginalBankCap.ToString("N0", CultureInfo.InvariantCulture)}. Set a higher number to raise it, up to {ServerRatesFile.BankCapMaximum.ToString("N0", CultureInfo.InvariantCulture)}. The game servers pick the change up while they run."));
        body.Children.Add(_problem);
        body.Children.Add(_result);
        var footer = new Border { Padding = new Thickness(22, 12), Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 1, 0, 0), Child = buttons };
        var stack = new StackPanel();
        stack.Children.Add(body);
        stack.Children.Add(footer);
        Content = stack;
        _bankCap.TextChanged += (_, _) => _problem.IsVisible = false;
        Show(Load());
    }

    public CheckBox JumpUpBox => _jumpUp;

    public TextBox BankCapBox => _bankCap;

    public Button SaveButton => _save;

    public TextBlock Problem => _problem;

    public TextBlock Result => _result;

    public void Save()
    {
        if (!ulong.TryParse(_bankCap.Text?.Trim() ?? string.Empty, NumberStyles.None, CultureInfo.InvariantCulture, out var cap) || cap > ServerRatesFile.BankCapMaximum)
        {
            ShowProblem($"'{_bankCap.Text}' cannot be saved. Use a whole number from 0 to {ServerRatesFile.BankCapMaximum.ToString("N0", CultureInfo.InvariantCulture)}.");
            return;
        }

        try
        {
            _file.JumpUp = _jumpUp.IsChecked == true;
            _file.BankCap = cap;
            var created = !_file.Existed;
            var outcome = _file.Save();
            if (outcome == RatesSaveOutcome.ConflictReloaded)
            {
                Show(true);
                ShowProblem("The file was changed by another program since it was read, so nothing was saved. It is shown again as it is now; make your change once more.");
                return;
            }

            LogHub.Write(LogHub.PanelSource, LogLevel.Info, "[server options] saved " + _file.Path);
            _problem.IsVisible = false;
            _result.Text = Applied(created);
            _result.IsVisible = true;
        }
        catch (HostingException ex)
        {
            ShowProblem(ex.Message);
        }
    }

    private bool Load()
    {
        try
        {
            _file.Load();
            return true;
        }
        catch (HostingException ex)
        {
            ShowProblem(ex.Message);
            _save.IsEnabled = false;
            return false;
        }
    }

    private void Show(bool loaded)
    {
        if (!loaded)
        {
            return;
        }

        _jumpUp.IsChecked = _file.JumpUp;
        _bankCap.Text = _file.BankCap.ToString(CultureInfo.InvariantCulture);
    }

    private string Applied(bool created)
    {
        if (!_serversRunning())
        {
            return "Saved. The servers read both options when they start.";
        }

        return created
            ? "Saved. The server options file is new, so restart the game servers for both options to take effect."
            : "Saved. The bank limit applies to the running game servers within a moment. Restart the game servers for Jump Up to take effect.";
    }

    private void ShowProblem(string text)
    {
        _result.IsVisible = false;
        _problem.Text = text;
        _problem.IsVisible = true;
    }

    private static TextBlock Describe(string text) => new() { Text = text, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
}
