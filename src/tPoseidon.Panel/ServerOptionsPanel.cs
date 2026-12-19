using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public enum ServerOptionsPart
{
    Both,
    JumpUp,
    BankCap,
    GuildPvp,
}

public sealed class ServerOptionsPanel : StackPanel
{
    private readonly ServerRatesFile _file;
    private readonly Func<bool> _serversRunning;
    private readonly ServerOptionsPart _part;
    private readonly CheckBox _jumpUp = new() { Content = Loc.T(Str.ServerOptionsPanelJumpUpGmAdlerStands) };
    private readonly CheckBox _abyssDungeon = new() { Content = Loc.T(Str.ServerOptionsPanelAbyssDungeonTheShipwreckDungeon) };
    private readonly CheckBox _guildSafe = new() { Content = Loc.T(Str.ServerOptionsPanelGuildMembersCantHurtEachOtherInPvp) };
    private readonly TextBox _bankCap = GmKit.Box(Loc.T(Str.ServerOptionsPanelForTheOriginalLimit), 220);
    private readonly TextBlock _problem = new() { Foreground = Tokens.Danger, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _result = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _save = new() { Content = Loc.T(Str.ChannelMaintenancePageSave), Height = 24, MinHeight = 0, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };

    public ServerOptionsPanel(PanelHost host, ServerOptionsPart part = ServerOptionsPart.Both)
        : this(new ServerRatesFile(ServerRatesFile.For((host ?? throw new ArgumentNullException(nameof(host))).Paths)), host.AnyServerRunning, part)
    {
    }

    public ServerOptionsPanel(ServerRatesFile file, Func<bool> serversRunning, ServerOptionsPart part = ServerOptionsPart.Both)
    {
        _part = part;
        _file = file ?? throw new ArgumentNullException(nameof(file));
        _serversRunning = serversRunning ?? throw new ArgumentNullException(nameof(serversRunning));
        _save.Classes.Add("primary");
        _save.Click += (_, _) => Save();
        Spacing = 8;
        if (part == ServerOptionsPart.GuildPvp)
        {
            Children.Add(_guildSafe);
            Children.Add(Describe(Loc.T(Str.ServerOptionsPanelWhenThisIsOnAttacksAndHarmful)));
        }

        if (part is ServerOptionsPart.Both or ServerOptionsPart.JumpUp)
        {
            Children.Add(_jumpUp);
            Children.Add(Describe(Loc.T(Str.ServerOptionsPanelGmAdlerRaisesACharacter)));
            Children.Add(_abyssDungeon);
            Children.Add(Describe(Loc.T(Str.ServerOptionsPanelAddsTheShipwreckDungeonFloors)));
        }

        if (part is ServerOptionsPart.Both or ServerOptionsPart.BankCap)
        {
            Children.Add(new TextBlock { Text = Loc.T(Str.ServerOptionsPanelMostGalderABankCan), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
            Children.Add(_bankCap);
            Children.Add(Describe(Loc.F(Str.ServerOptionsPanelMeansTheOriginalLimitOf, ServerRatesFile.OriginalBankCap.ToString("N0", CultureInfo.InvariantCulture), ServerRatesFile.BankCapMaximum.ToString("N0", CultureInfo.InvariantCulture))));
        }

        Children.Add(_problem);
        Children.Add(_result);
        Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = _save });
        _bankCap.TextChanged += (_, _) => _problem.IsVisible = false;
        Show(Load());
    }

    public CheckBox JumpUpBox => _jumpUp;

    public CheckBox AbyssDungeonBox => _abyssDungeon;

    public CheckBox GuildSafeBox => _guildSafe;

    public TextBox BankCapBox => _bankCap;

    public Button SaveButton => _save;

    public TextBlock Problem => _problem;

    public TextBlock Result => _result;

    public void Save()
    {
        var cap = _file.BankCap;
        if (_part is ServerOptionsPart.Both or ServerOptionsPart.BankCap && (!ulong.TryParse(_bankCap.Text?.Trim() ?? string.Empty, NumberStyles.None, CultureInfo.InvariantCulture, out cap) || cap > ServerRatesFile.BankCapMaximum))
        {
            ShowProblem(Loc.F(Str.ServerOptionsPanelCannotBeSavedUseA, _bankCap.Text, ServerRatesFile.BankCapMaximum.ToString("N0", CultureInfo.InvariantCulture)));
            return;
        }

        try
        {
            if (_part is ServerOptionsPart.Both or ServerOptionsPart.JumpUp)
            {
                _file.JumpUp = _jumpUp.IsChecked == true;
                _file.AbyssDungeon = _abyssDungeon.IsChecked == true;
            }

            if (_part == ServerOptionsPart.GuildPvp)
            {
                _file.GuildMembersSafeInPvp = _guildSafe.IsChecked == true;
            }

            if (_part is ServerOptionsPart.Both or ServerOptionsPart.BankCap)
            {
                _file.BankCap = cap;
            }

            var created = !_file.Existed;
            var outcome = _file.Save();
            if (outcome == RatesSaveOutcome.ConflictReloaded)
            {
                Show(true);
                ShowProblem(Loc.T(Str.ServerOptionsPanelTheFileWasChangedBy));
                return;
            }

            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.ServerOptionsPanelServerOptionsSaved, _file.Path));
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
        _abyssDungeon.IsChecked = _file.AbyssDungeon;
        _guildSafe.IsChecked = _file.GuildMembersSafeInPvp;
        _bankCap.Text = _file.BankCap.ToString(CultureInfo.InvariantCulture);
    }

    private string Applied(bool created)
    {
        if (_part == ServerOptionsPart.GuildPvp)
        {
            return !_serversRunning()
                ? Loc.T(Str.ServerOptionsPanelSavedTheServersReadThisOption)
                : created
                    ? Loc.T(Str.ServerOptionsPanelSavedTheOptionsFileIsNew)
                    : Loc.T(Str.ServerOptionsPanelSavedTheRunningServersApplyThis);
        }

        if (!_serversRunning())
        {
            return Loc.T(Str.ServerOptionsPanelSavedTheServersReadBoth);
        }

        return created
            ? Loc.T(Str.ServerOptionsPanelSavedTheServerOptionsFile)
            : Loc.T(Str.ServerOptionsPanelSavedTheBankLimitApplies);
    }

    private void ShowProblem(string text)
    {
        _result.IsVisible = false;
        _problem.Text = text;
        _problem.IsVisible = true;
    }

    private static TextBlock Describe(string text) => new() { Text = text, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
}
