using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed class LevelCapPanel : StackPanel
{
    private readonly ServerRatesFile _file;
    private readonly Func<bool> _serversRunning;
    private readonly Func<string> _clientFolder;
    private readonly TextBox _cap = GmKit.Box(Loc.T(Str.LevelCapBox), 220);
    private readonly TextBlock _limit = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _problem = new() { Foreground = Tokens.Danger, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _result = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _save = GmKit.Plain(Loc.T(Str.ChannelMaintenancePageSave), primary: true);

    public LevelCapPanel(ServerRatesFile file, Func<bool> serversRunning, Func<string> clientFolder)
    {
        _file = file ?? throw new ArgumentNullException(nameof(file));
        _serversRunning = serversRunning ?? throw new ArgumentNullException(nameof(serversRunning));
        _clientFolder = clientFolder ?? throw new ArgumentNullException(nameof(clientFolder));
        Spacing = 8;
        Children.Add(Describe(Loc.T(Str.LevelCapNote)));
        Children.Add(_cap);
        Children.Add(_limit);
        Children.Add(Describe(Loc.F(Str.LevelCapClientNote, GrowthCharts.LastLevel)));
        Children.Add(_problem);
        Children.Add(_result);
        Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = _save });
        _cap.TextChanged += (_, _) =>
        {
            _problem.IsVisible = false;
            _result.IsVisible = false;
        };
        _save.Click += (_, _) => Save();
        Reload();
    }

    public TextBox CapBox => _cap;

    public TextBlock Limit => _limit;

    public Button SaveButton => _save;

    public TextBlock Problem => _problem;

    public TextBlock Result => _result;

    public int? TableLimit => LevelCapLimit.For(_clientFolder());

    public void Reload()
    {
        try
        {
            if (!_file.HasChanges) _file.Load();
            _save.IsEnabled = true;
            _cap.Text = _file.LevelCap.ToString(CultureInfo.InvariantCulture);
        }
        catch (HostingException ex)
        {
            ShowProblem(ex.Message);
            _save.IsEnabled = false;
        }

        _limit.Text = TableLimit is { } top ? Loc.F(Str.LevelCapTableLimit, top) : Loc.T(Str.LevelCapNoTable);
    }

    public bool Save()
    {
        var highest = TableLimit ?? ServerRatesFile.LevelCapMaximum;
        if (!int.TryParse(_cap.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value > highest)
        {
            WizardPage.Mark(_cap, true);
            ShowProblem(Loc.F(Str.LevelCapRefused, _cap.Text, highest));
            return false;
        }

        try
        {
            WizardPage.Mark(_cap, false);
            _file.LevelCap = value;
            var outcome = _file.Save();
            if (outcome == RatesSaveOutcome.ConflictReloaded)
            {
                Reload();
                ShowProblem(Loc.T(Str.ServerOptionsPanelTheFileWasChangedBy));
                return false;
            }

            _problem.IsVisible = false;
            _result.Text = Loc.T(_serversRunning() ? Str.LevelCapSaved : Str.LevelCapSavedLater);
            _result.IsVisible = true;
            return true;
        }
        catch (HostingException ex)
        {
            ShowProblem(ex.Message);
            return false;
        }
    }

    private void ShowProblem(string text)
    {
        _result.IsVisible = false;
        _problem.Text = text;
        _problem.IsVisible = true;
    }

    private static TextBlock Describe(string text) => new() { Text = text, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
}
