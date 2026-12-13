using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed class ServerRatesPanel : StackPanel
{
    public static IReadOnlyList<int> Presets { get; } = [1, 2, 5, 10];

    private readonly ServerRatesFile _file;
    private readonly Func<bool> _serversRunning;
    private readonly Dictionary<ServerRate, TextBox> _boxes = [];
    private readonly Dictionary<(ServerRate, int), Button> _presets = [];
    private readonly TextBlock _problem = new() { Foreground = Tokens.Danger, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _result = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _save = GmKit.Plain(Loc.T(Str.ChannelMaintenancePageSave), primary: true);
    private bool _filling;

    public ServerRatesPanel(ServerRatesFile file, Func<bool> serversRunning, bool withSave = true)
    {
        _file = file ?? throw new ArgumentNullException(nameof(file));
        _serversRunning = serversRunning ?? throw new ArgumentNullException(nameof(serversRunning));
        Spacing = 10;
        AddRow(ServerRate.Exp, Str.RatesExp, Str.RatesExpNote);
        AddRow(ServerRate.Tm, Str.RatesTm, Str.RatesTmNote);
        AddRow(ServerRate.Galder, Str.RatesGalder, Str.RatesGalderNote);
        AddRow(ServerRate.Drop, Str.RatesDrop, Str.RatesDropNote);
        Children.Add(_problem);
        Children.Add(_result);
        if (withSave) Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = _save });
        _save.Click += (_, _) => Save();
        Reload();
    }

    public TextBox Box(ServerRate rate) => _boxes[rate];

    public Button Preset(ServerRate rate, int times) => _presets[(rate, times)];

    public Button SaveButton => _save;

    public TextBlock Problem => _problem;

    public TextBlock Result => _result;

    public void Reload()
    {
        try
        {
            if (!_file.HasChanges) _file.Load();
            _save.IsEnabled = true;
        }
        catch (HostingException ex)
        {
            ShowProblem(ex.Message);
            _save.IsEnabled = false;
            return;
        }

        _filling = true;
        foreach (var (rate, box) in _boxes) box.Text = Text(_file.Rate(rate));
        _filling = false;
        _problem.IsVisible = false;
        Mark();
    }

    public static string Summary(ServerRatesFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            file.Load();
        }
        catch (HostingException ex)
        {
            return ex.Message;
        }

        return string.Join("  ·  ", new[] { (ServerRate.Exp, Str.RatesExp), (ServerRate.Tm, Str.RatesTm), (ServerRate.Galder, Str.RatesGalder), (ServerRate.Drop, Str.RatesDrop) }
            .Select(entry => $"{Loc.T(entry.Item2)} ×{Text(file.Rate(entry.Item1))}"));
    }

    public bool Save()
    {
        var wanted = new Dictionary<ServerRate, double>();
        foreach (var (rate, box) in _boxes)
        {
            if (!TryRead(box.Text, out var value) || !ServerRatesFile.IsValidRate(rate, value))
            {
                WizardPage.Mark(box, true);
                ShowProblem(Loc.F(Str.RatesNotARate, box.Text, Text(ServerRatesFile.MaximumOf(rate))));
                return false;
            }

            wanted[rate] = value;
        }

        try
        {
            if (!_file.Existed && wanted.Values.All(value => value == 1)) return Saved();
            var outcome = RatesSaveOutcome.ConflictReloaded;
            for (var attempt = 0; attempt < 3 && outcome != RatesSaveOutcome.Saved; attempt++)
            {
                foreach (var (rate, value) in wanted) _file.SetRate(rate, value);
                outcome = _file.Save();
            }

            if (outcome != RatesSaveOutcome.Saved)
            {
                ShowProblem(Loc.T(Str.ServerOptionsPanelTheFileWasChangedBy));
                return false;
            }

            return Saved();
        }
        catch (HostingException ex)
        {
            ShowProblem(ex.Message);
            return false;
        }
    }

    private bool Saved()
    {
        _problem.IsVisible = false;
        _result.Text = Loc.T(_serversRunning() ? Str.RatesSavedNow : Str.RatesSavedLater);
        _result.IsVisible = true;
        return true;
    }

    private void AddRow(ServerRate rate, Str name, Str note)
    {
        var box = WizardPage.Box(string.Empty, null, false, 70);
        box.TextChanged += (_, _) =>
        {
            if (_filling) return;
            _problem.IsVisible = false;
            _result.IsVisible = false;
            WizardPage.Mark(box, false);
            Mark();
        };
        _boxes[rate] = box;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        line.Children.Add(new TextBlock { Text = Loc.T(name), Width = 110, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        line.Children.Add(box);
        foreach (var times in Presets)
        {
            var value = times;
            var preset = GmKit.Plain(Times(value));
            preset.MinWidth = 40;
            preset.HorizontalContentAlignment = HorizontalAlignment.Center;
            preset.Click += (_, _) => box.Text = Text(value);
            _presets[(rate, value)] = preset;
            line.Children.Add(preset);
        }

        var row = new StackPanel { Spacing = 2 };
        row.Children.Add(line);
        row.Children.Add(new TextBlock { Text = Loc.T(note), Margin = new Thickness(114, 0, 0, 0), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap });
        Children.Add(row);
    }

    private void Mark()
    {
        foreach (var ((rate, times), button) in _presets)
        {
            button.Classes.Set("primary", TryRead(_boxes[rate].Text, out var value) && value == times);
        }
    }

    private void ShowProblem(string text)
    {
        _result.IsVisible = false;
        _problem.Text = text;
        _problem.IsVisible = true;
    }

    private static string Times(int value) => "×" + value.ToString(CultureInfo.InvariantCulture);

    private static string Text(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static bool TryRead(string? text, out double value) =>
        double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
}

public sealed class RatesPage : WizardPage
{
    public RatesPage(SetupState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Rates = new ServerRatesPanel(new ServerRatesFile(ServerRatesFile.For(state.Paths)), () => false, withSave: false);
        Children.Add(Rates);
    }

    public ServerRatesPanel Rates { get; }

    public override string Title => Loc.T(Str.RatesTitle);

    public override string Subtitle => Loc.T(Str.RatesSubtitle);

    public override string StepName => Loc.T(Str.RatesTitle);

    public override Task<bool> LeaveAsync() => Task.FromResult(Rates.Save());
}
