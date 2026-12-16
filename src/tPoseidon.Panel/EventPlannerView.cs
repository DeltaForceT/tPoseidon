using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using tPoseidon.Core.Common;

namespace tPoseidon.Panel;

public sealed class EventPlannerView : StackPanel
{
    private const double MonthCell = 96;
    private const double WeekCell = 230;
    private const double DayCell = 360;

    private readonly EventsModel _model;
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
    private readonly Button _previous = GmKit.Plain(Loc.T(Str.EventsPlanPrevious));
    private readonly Button _next = GmKit.Plain(Loc.T(Str.EventsPlanNext));
    private readonly Button _today = GmKit.Plain(Loc.T(Str.EventsToday));
    private readonly ToggleButton _month = Chip(Loc.T(Str.EventsViewMonth));
    private readonly ToggleButton _week = Chip(Loc.T(Str.EventsViewWeek));
    private readonly ToggleButton _dayView = Chip(Loc.T(Str.EventsViewDay));
    private readonly StackPanel _grid = new() { Spacing = 2 };
    private readonly StackPanel _picked = new() { Spacing = 6 };
    private readonly TextBlock _dayHeading = new() { FontWeight = FontWeight.SemiBold };
    private readonly StackPanel _dayEntries = new() { Spacing = 3 };
    private readonly ComboBox _eventChoice = new() { Height = 22, MinHeight = 0, Width = 260, FontSize = Tokens.FontSizeBody, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBox _from = GmKit.Box("2026-12-24 06:00", 130);
    private readonly TextBox _until = GmKit.Box("2026-12-26 06:00", 130);
    private readonly CheckBox _everyYear = new() { Content = Loc.T(Str.EventsEveryYear) };
    private readonly Button _plan = GmKit.Plain(Loc.T(Str.EventsPlanApply), primary: true);
    private readonly Button _take = GmKit.Plain(Loc.T(Str.EventsPlanTakeOff));
    private readonly Button _newMine = GmKit.Plain(Loc.T(Str.EventsPlanNewMine));
    private readonly Button _newRates = GmKit.Plain(Loc.T(Str.EventsPlanNewRates));
    private readonly TextBlock _clash = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.Warning };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly List<ServerEvent> _choices = [];
    private PlanEntry? _dragged;
    private Point? _pressed;
    private PlanEntry? _pressedEntry;
    private bool _filling;

    public EventPlannerView(EventsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
        var bar = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var control in new Control[] { _previous, _next, _today, _title, _month, _week, _dayView }) bar.Children.Add(control);
        foreach (var control in bar.Children.OfType<Button>()) control.Margin = new Thickness(0, 0, 4, 4);
        var form = GmKit.Section(Loc.T(Str.EventsPlanThisDay), Loc.T(Str.EventsPlanNote), _dayHeading, _dayEntries, GmKit.Line(GmKit.Field(Loc.T(Str.EventsPlanEvent), _eventChoice), GmKit.Field(Loc.T(Str.EventsFrom), _from), GmKit.Field(Loc.T(Str.EventsUntil), _until)), _everyYear, GmKit.Line(_plan, _take), GmKit.Line(_newMine, _newRates), _clash, _status);
        _picked.Children.Add(form);
        Children.Add(GmKit.Hint(Loc.T(Str.EventsPlannerHint)));
        Children.Add(bar);
        Children.Add(Legend());
        Children.Add(_grid);
        Children.Add(_picked);
        Wire();
        _model.Changed += Refresh;
        Refresh();
    }

    public EventsModel Model => _model;

    public StackPanel Days => _grid;

    public Button PreviousButton => _previous;

    public Button NextButton => _next;

    public Button TodayButton => _today;

    public ToggleButton MonthButton => _month;

    public ToggleButton WeekButton => _week;

    public ToggleButton DayButton => _dayView;

    public ComboBox EventChoice => _eventChoice;

    public TextBox FromBox => _from;

    public TextBox UntilBox => _until;

    public Button PlanButton => _plan;

    public Button TakeOffButton => _take;

    public Button NewMineButton => _newMine;

    public Button NewRatesButton => _newRates;

    public TextBlock Clash => _clash;

    public TextBlock Title => _title;

    public IReadOnlyList<Border> Cells => _grid.Children.OfType<Grid>().SelectMany(row => row.Children.OfType<Border>()).Where(cell => cell.Tag is DateTime).ToList();

    public IReadOnlyList<Button> Chips => Cells.SelectMany(cell => ((StackPanel)((Grid)cell.Child!).Children[1]).Children.OfType<Button>()).ToList();

    public static string Describe(PlanLook look) => Loc.T(look switch
    {
        PlanLook.Past => Str.EventsLegendPast,
        PlanLook.Active => Str.EventsLegendActive,
        PlanLook.Upcoming => Str.EventsLegendUpcoming,
        _ => Str.EventsLegendNotPlanned,
    });

    public void Drop(PlanEntry entry, DateTime day) => _model.MoveEntry(entry, day);

    private static ToggleButton Chip(string text)
    {
        var chip = new ToggleButton { Content = text, Height = GameSkin.ControlHeight + 4, MinHeight = 0, Padding = new Thickness(12, 0), Margin = new Thickness(0, 0, 4, 4), VerticalContentAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary };
        chip.Classes.Add("chip");
        return chip;
    }

    private static (IBrush Back, IBrush Edge, IBrush Text) Colors(PlanLook look) => look switch
    {
        PlanLook.Active => (Tokens.SuccessTint, Tokens.Success, Tokens.TextPrimary),
        PlanLook.Upcoming => (Tokens.InfoTint, Tokens.Accent, Tokens.TextPrimary),
        PlanLook.Past => (Tokens.Surface2, Tokens.BorderSubtle, Tokens.TextMuted),
        _ => (Brushes.Transparent, Tokens.TextMuted, Tokens.TextSecondary),
    };

    private static WrapPanel Legend()
    {
        var line = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var look in new[] { PlanLook.Upcoming, PlanLook.Active, PlanLook.Past, PlanLook.NotPlanned })
        {
            var (back, edge, text) = Colors(look);
            line.Children.Add(new Border { Width = 14, Height = 14, Background = back, BorderBrush = edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(new TextBlock { Text = Describe(look), Foreground = text, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center });
        }

        line.Children.Add(new Border { Width = 14, Height = 14, BorderBrush = Tokens.Danger, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new TextBlock { Text = Loc.T(Str.EventsLegendClash), Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    private void Wire()
    {
        _previous.Click += (_, _) => _model.StepPlanner(-1);
        _next.Click += (_, _) => _model.StepPlanner(1);
        _today.Click += (_, _) => _model.PlannerToday();
        _month.Click += (_, _) => _model.ShowView(PlanView.Month);
        _week.Click += (_, _) => _model.ShowView(PlanView.Week);
        _dayView.Click += (_, _) => _model.ShowView(PlanView.Day);
        _eventChoice.SelectionChanged += (_, _) =>
        {
            if (!_filling) FillDates();
        };
        _plan.Click += async (_, _) => await PlanAsync().ConfigureAwait(true);
        _take.Click += (_, _) =>
        {
            if (Chosen() is { } item) _model.Unplan(item.Id);
        };
        _newMine.Click += async (_, _) => await NewAsync(rates: false).ConfigureAwait(true);
        _newRates.Click += async (_, _) => await NewAsync(rates: true).ConfigureAwait(true);
    }

    private ServerEvent? Chosen() => _eventChoice.SelectedIndex >= 0 && _eventChoice.SelectedIndex < _choices.Count ? _choices[_eventChoice.SelectedIndex] : null;

    private async Task PlanAsync()
    {
        if (Chosen() is not { } item) return;
        if (!DropsPage.TryDate(_from.Text, out var from) || !DropsPage.TryDate(_until.Text, out var until) || from is null || until is null || from >= until)
        {
            _model.Say(Loc.T(Str.DropsBadDate), problem: true);
            return;
        }

        _model.PlanEvent(item.Id, from.Value, until.Value, _everyYear.IsChecked == true);
        await _model.RefreshLooksAsync(item.Id).ConfigureAwait(true);
    }

    private async Task NewAsync(bool rates)
    {
        if (_model.NewOnDay(rates, _model.PickedDay)) await _model.RefreshLooksAsync(_model.SelectedId).ConfigureAwait(true);
    }

    private void FillDates()
    {
        if (Chosen() is not { } item) return;
        var day = _model.PickedDay;
        var (from, until) = item.Occurrences(day, day.AddDays(1)) is [var first, ..] ? first : EventPlanner.PlanOnDay(item, day) is { From: { } start, Until: { } end } ? (start, end) : (day, day + EventPlanner.DefaultLength);
        _from.Text = DropsModel.Text(from);
        _until.Text = DropsModel.Text(until);
        _everyYear.IsChecked = item.EveryYear;
    }

    public void Refresh()
    {
        _filling = true;
        try
        {
            if (!_model.PlannerOpen) return;
            var first = _model.FirstDay();
            var count = _model.DayCount();
            var format = Loc.Culture.DateTimeFormat;
            _title.Text = _model.View switch
            {
                PlanView.Month => format.MonthNames[_model.Anchor.Month - 1] + " " + _model.Anchor.Year.ToString(CultureInfo.InvariantCulture),
                PlanView.Week => first.ToString("d", Loc.Culture) + " - " + first.AddDays(6).ToString("d", Loc.Culture),
                _ => _model.Anchor.ToString("D", Loc.Culture),
            };
            _month.IsChecked = _model.View == PlanView.Month;
            _week.IsChecked = _model.View == PlanView.Week;
            _dayView.IsChecked = _model.View == PlanView.Day;
            ShowGrid(first, count);
            ShowPicked();
        }
        finally
        {
            _filling = false;
        }
    }

    private void ShowGrid(DateTime first, int count)
    {
        _grid.Children.Clear();
        var entries = _model.PlanEntries(first, first.AddDays(count));
        var columns = count == 1 ? 1 : 7;
        if (columns == 7) _grid.Children.Add(Header());
        var height = _model.View switch { PlanView.Month => MonthCell, PlanView.Week => WeekCell, _ => DayCell };
        for (var rowStart = 0; rowStart < count; rowStart += columns)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", columns))) };
            for (var column = 0; column < columns; column++)
            {
                var cell = Cell(first.AddDays(rowStart + column), entries, height);
                Avalonia.Controls.Grid.SetColumn(cell, column);
                row.Children.Add(cell);
            }

            _grid.Children.Add(row);
        }
    }

    private static Grid Header()
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*") };
        var names = Loc.Culture.DateTimeFormat.AbbreviatedDayNames;
        for (var day = 0; day < 7; day++)
        {
            var name = new TextBlock { Text = names[day], Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
            Avalonia.Controls.Grid.SetColumn(name, day);
            row.Children.Add(name);
        }

        return row;
    }

    private Border Cell(DateTime day, IReadOnlyList<PlanEntry> entries, double height)
    {
        var today = day == _model.Now().Date;
        var picked = day == _model.PickedDay;
        var outside = _model.View == PlanView.Month && day.Month != _model.Anchor.Month;
        var onDay = entries.Where(entry => entry.Touches(day, day.AddDays(1))).ToList();
        var number = new TextBlock { Text = day.Day.ToString(CultureInfo.InvariantCulture), FontWeight = today ? FontWeight.Bold : FontWeight.Normal, Foreground = today ? Tokens.Accent : outside ? Tokens.TextMuted : Tokens.TextPrimary, FontSize = Tokens.FontSizeCaption };
        var chips = new StackPanel { Spacing = 2 };
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        layout.Children.Add(number);
        Avalonia.Controls.Grid.SetRow(chips, 1);
        layout.Children.Add(chips);
        var fit = _model.View == PlanView.Month ? 3 : int.MaxValue;
        foreach (var entry in onDay.Take(fit)) chips.Children.Add(Chip(entry, day, onDay));
        if (onDay.Count > fit) chips.Children.Add(new TextBlock { Text = Loc.F(Str.EventsPlanMore, (onDay.Count - fit).ToString(CultureInfo.InvariantCulture)), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted });
        var cell = new Border { Tag = day, MinHeight = height, Margin = new Thickness(1), Padding = new Thickness(4), CornerRadius = new CornerRadius(4), Background = picked ? Tokens.Surface3 : outside ? Tokens.Surface0 : Tokens.Surface1, BorderBrush = picked ? Tokens.Accent : Tokens.BorderSubtle, BorderThickness = new Thickness(picked ? 2 : 1), Child = layout };
        cell.PointerPressed += (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<Button>() is not null) return;
            _model.PickDay(day);
        };
        DragDrop.SetAllowDrop(cell, true);
        cell.AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = _dragged is null ? DragDropEffects.None : DragDropEffects.Move);
        cell.AddHandler(DragDrop.DropEvent, (_, _) =>
        {
            if (_dragged is { } moved)
            {
                _dragged = null;
                Drop(moved, day);
            }
        });
        return cell;
    }

    private Button Chip(PlanEntry entry, DateTime day, IReadOnlyList<PlanEntry> onDay)
    {
        var (back, edge, text) = Colors(entry.Look);
        var clash = EventPlanner.HasClash(entry, onDay);
        var detail = _model.View == PlanView.Month ? string.Empty : TimeText(entry, day);
        var content = new StackPanel { Children = { new TextBlock { Text = entry.Event.Name, Foreground = text, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis } } };
        if (detail.Length > 0) content.Children.Add(new TextBlock { Text = detail, Foreground = text, FontSize = Tokens.FontSizeCaption, Opacity = 0.8 });
        var button = new Button { Content = content, Background = back, BorderBrush = clash ? Tokens.Danger : edge, BorderThickness = new Thickness(clash ? 2 : 1), Padding = new Thickness(4, 1), MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Tag = entry };
        ToolTip.SetTip(button, entry.Event.Name + " · " + DropsModel.Text(entry.From) + " - " + DropsModel.Text(entry.Until) + " · " + Describe(entry.Look));
        button.Click += (_, _) =>
        {
            _model.Choose(entry.Event.Id);
            _model.PickDay(day);
            SelectEvent(entry.Event.Id);
        };
        button.PointerPressed += (_, e) =>
        {
            _pressed = e.GetPosition(button);
            _pressedEntry = entry;
        };
        button.PointerMoved += async (_, e) =>
        {
            if (_pressed is not { } start || _pressedEntry is null || !e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) return;
            var position = e.GetPosition(button);
            if (Math.Abs(position.X - start.X) + Math.Abs(position.Y - start.Y) < 8) return;
            _dragged = _pressedEntry;
            _pressed = null;
            _pressedEntry = null;
            var data = new DataObject();
            data.Set(DataFormats.Text, entry.Event.Id);
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move).ConfigureAwait(true);
            _dragged = null;
        };
        button.PointerReleased += (_, _) =>
        {
            _pressed = null;
            _pressedEntry = null;
        };
        return button;
    }

    private static string TimeText(PlanEntry entry, DateTime day)
    {
        var start = entry.From < day ? day : entry.From;
        var end = entry.Until > day.AddDays(1) ? day.AddDays(1) : entry.Until;
        return (entry.From < day ? "..." : start.ToString("t", Loc.Culture)) + " - " + (entry.Until > day.AddDays(1) ? "..." : end.ToString("t", Loc.Culture));
    }

    private void SelectEvent(string id)
    {
        var at = _choices.FindIndex(item => item.Id == id);
        if (at >= 0) _eventChoice.SelectedIndex = at;
        FillDates();
    }

    private void ShowPicked()
    {
        var day = _model.PickedDay;
        _choices.Clear();
        _choices.AddRange(_model.Events);
        var selected = _model.SelectedId;
        _eventChoice.ItemsSource = _choices.Select(item => item.Name).ToList();
        _dayEntries.Children.Clear();
        var all = _model.PlanEntriesShown();
        var onDay = all.Where(entry => entry.Touches(day, day.AddDays(1))).ToList();
        _dayHeading.Text = day.ToString("D", Loc.Culture);
        foreach (var entry in onDay)
        {
            var line = Describe(entry.Look) + " · " + DropsModel.Text(entry.From) + " - " + DropsModel.Text(entry.Until);
            var rates = EventsModel.RatesText(entry.Event.Boost);
            _dayEntries.Children.Add(new TextBlock { Text = entry.Event.Name + " · " + line + (rates.Length > 0 ? " · " + rates : string.Empty) + (entry.Event.EveryYear ? " · " + Loc.T(Str.EventsEveryYear) : string.Empty), TextWrapping = TextWrapping.Wrap, Foreground = Colors(entry.Look).Text });
        }

        if (onDay.Count == 0) _dayEntries.Children.Add(GmKit.Hint(Loc.T(Str.EventsPlanNothing)));
        var clashes = onDay.Where(entry => EventPlanner.HasClash(entry, onDay)).ToList();
        _clash.IsVisible = clashes.Count > 0;
        if (clashes.Count > 0)
        {
            var overlap = EventPlanner.BoostOverlap(clashes[0], onDay);
            var together = EventsModel.RatesText(overlap);
            _clash.Text = Loc.F(Str.EventsPlanClash, string.Join(", ", clashes.Select(entry => entry.Event.Name).Distinct())) + (together.Length > 0 ? " " + Loc.F(Str.EventsPlanClashRates, together) : string.Empty) + " " + Loc.T(Str.EventsOverlapNote);
        }

        _status.Text = _model.Status;
        _status.IsVisible = _status.Text.Length > 0;
        _status.Foreground = _model.StatusIsProblem ? Tokens.Warning : Tokens.Success;
        var at = _choices.FindIndex(item => item.Id == selected);
        _eventChoice.SelectedIndex = at >= 0 ? at : _choices.Count > 0 ? 0 : -1;
        FillDates();
        _plan.IsEnabled = _take.IsEnabled = _choices.Count > 0;
    }
}
