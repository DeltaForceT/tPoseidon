using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.Common;
using tPoseidon.Core.MapArt;
using tPoseidon.Core.MapEdit;

namespace tPoseidon.Panel;

public sealed class EventsPage : StackPanel
{
    private const double PictureSide = 132;

    private readonly EventsModel _model;
    private readonly Window? _owner;
    private readonly TextBlock _note = Text();
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("250,12,*") };
    private readonly StackPanel _events = new() { Spacing = 3 };
    private readonly StackPanel _ready = new() { Spacing = 5 };
    private readonly Button _own = Wide(Loc.T(Str.EventsMakeOwn));
    private readonly StackPanel _right = new() { Spacing = 10 };
    private readonly TextBlock _state = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _name = GmKit.Box(string.Empty, 260);
    private readonly Button _start = GmKit.Plain(Loc.T(Str.EventsStartNow), primary: true);
    private readonly Button _stop = GmKit.Plain(Loc.T(Str.EventsStop), primary: true);
    private readonly Button _byDate = GmKit.Plain(Loc.T(Str.EventsFollowDates));
    private readonly Button _remove = GmKit.Plain(Loc.T(Str.EventsRemove));
    private readonly TextBlock _status = Text();
    private readonly TextBox _from = GmKit.Box("2026-10-18 06:00", 130);
    private readonly TextBox _until = GmKit.Box("2026-11-02 06:00", 130);
    private readonly CheckBox _everyYear = new() { Content = Loc.T(Str.EventsEveryYear) };
    private readonly TextBox _exp = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBox _tm = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBox _galder = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBox _drop = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBox _compound = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBox _maturing = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBox _refine = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBox _spot = GmKit.Box(string.Empty, 60, "1");
    private readonly TextBlock _active = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _showList = GmKit.Plain(Loc.T(Str.EventsViewList), primary: true);
    private readonly Button _showPlanner = GmKit.Plain(Loc.T(Str.EventsViewPlanner));
    private readonly Button _addRates = Wide(Loc.T(Str.EventsRatesKind));
    private readonly EventPlannerView _planner;
    private readonly TextBox _startMessage = GmKit.Lines(string.Empty, 44);
    private readonly TextBox _endMessage = GmKit.Lines(string.Empty, 44);
    private readonly TextBox _remind = GmKit.Box(string.Empty, 60, "0");
    private readonly List<Button> _saves = [];
    private readonly StackPanel _people = new() { Spacing = 2 };
    private readonly ComboBox _standers = new() { Height = 22, MinHeight = 0, Width = 240, FontSize = Tokens.FontSizeBody, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ContentControl _guestMap = new();
    private readonly Button _addGuest = GmKit.Plain(Loc.T(Str.DropsAdd), primary: true);
    private readonly StackPanel _monsters = new() { Spacing = 2 };
    private readonly ContentControl _monsterMap = new();
    private readonly ContentControl _monsterKind = new();
    private readonly TextBox _monsterCount = GmKit.Box(string.Empty, 60, "10");
    private readonly Button _addMonster = GmKit.Plain(Loc.T(Str.DropsAdd), primary: true);
    private readonly StackPanel _drops = new() { Spacing = 2 };
    private readonly Button _editDrops = GmKit.Plain(Loc.T(Str.EventsEditDrops), primary: true);
    private readonly StackPanel _places = new() { Spacing = 8 };
    private readonly StackPanel _packs = new() { Spacing = 2 };
    private readonly TextBlock _noPacks = GmKit.Hint(Loc.T(Str.EventsNoPacks));
    private ServerEvent? _shown;
    private IReadOnlyList<EventStander> _choices = [];
    private int _guestOn;
    private int _monsterOn;
    private int _monsterType;
    private bool _filling;

    public EventsPage(EventsModel model, Window? owner = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _owner = owner;
        Spacing = 10;
        _planner = new EventPlannerView(_model);
        Children.Add(_note);
        Children.Add(GmKit.Line(_showList, _showPlanner));
        Children.Add(_active);
        ListSection = GmKit.Section(Loc.T(Str.EventsYours), null, _events);
        AddSection = GmKit.Section(Loc.T(Str.EventsAdd), Loc.T(Str.EventsAddNote), _ready, _addRates, GmKit.Hint(Loc.T(Str.EventsRatesAddNote)), _own);
        _body.Children.Add(new StackPanel { Spacing = 10, Children = { ListSection, AddSection } });
        HeadSection = GmKit.Section(Loc.T(Str.EventsThis), null, GmKit.Line(GmKit.Field(Loc.T(Str.EventsName), _name), Save()), _state, GmKit.Line(_start, _stop, _byDate, _remove), _status);
        _state.Margin = new Thickness(0, 0, 0, 6);
        _everyYear.Margin = new Thickness(0, 0, 0, 6);
        Tabs = new GmTabs(
            null,
            new GmTab(Loc.T(Str.EventsTabTime), GmKit.Hint(Loc.T(Str.EventsTimeNote)), GmKit.Line(GmKit.Field(Loc.T(Str.EventsFrom), _from), GmKit.Field(Loc.T(Str.EventsUntil), _until)), _everyYear, GmKit.Line(Save())),
            new GmTab(Loc.T(Str.EventsTabRates), GmKit.Hint(Loc.T(Str.EventsOverlapNote)), Title(Str.EventsBonuses), GmKit.Hint(Loc.T(Str.EventsBonusesNote)), GmKit.Line(GmKit.Field(Loc.T(Str.RatesExp), _exp), GmKit.Field(Loc.T(Str.RatesTm), _tm), GmKit.Field(Loc.T(Str.RatesGalder), _galder), GmKit.Field(Loc.T(Str.RatesDrop), _drop)), Title(Str.EventsChancesTitle), GmKit.Hint(Loc.T(Str.EventsChancesNote)), GmKit.Line(GmKit.Field(Loc.T(Str.EventsRateCompound), _compound), GmKit.Field(Loc.T(Str.EventsRateMaturing), _maturing), GmKit.Field(Loc.T(Str.EventsRateRefine), _refine), GmKit.Field(Loc.T(Str.EventsRateSpot), _spot)), GmKit.Line(Save())),
            new GmTab(Loc.T(Str.EventsTabMessages), GmKit.Hint(Loc.T(Str.EventsMessagesNote)), Title(Str.EventsStartMessage), _startMessage, GmKit.Line(GmKit.Field(Loc.T(Str.EventsRemind), _remind)), Title(Str.EventsEndMessage), _endMessage, GmKit.Line(Save())),
            new GmTab(Loc.T(Str.EventsTabPeople), GmKit.Hint(Loc.T(Str.EventsPeopleNote)), _people, Title(Str.EventsGuestTitle), GmKit.Hint(Loc.T(Str.EventsGuestNote)), GmKit.Line(GmKit.Field(Loc.T(Str.EventsMap), _guestMap), GmKit.Field(Loc.T(Str.EventsNpc), _standers), _addGuest)),
            new GmTab(Loc.T(Str.DropsMonsters), GmKit.Hint(Loc.T(Str.EventsMonstersNote)), _monsters, GmKit.Line(GmKit.Field(Loc.T(Str.EventsMap), _monsterMap), GmKit.Field(Loc.T(Str.EventsMonster), _monsterKind), GmKit.Field(Loc.T(Str.DropsCount), _monsterCount), _addMonster)),
            new GmTab(Loc.T(Str.DropsTitle), GmKit.Hint(Loc.T(Str.EventsDropsNote)), GmKit.Line(_editDrops), _drops),
            new GmTab(Loc.T(Str.EventsTabLooks), GmKit.Hint(Loc.T(Str.EventsLooksNote)), _places, Title(Str.EventsPacksTitle), GmKit.Hint(Loc.T(Str.EventsPacksNote)), _noPacks, _packs));
        TabsSection = new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 10), Child = Tabs };
        _right.Children.Add(HeadSection);
        _right.Children.Add(TabsSection);
        Grid.SetColumn(_right, 2);
        _body.Children.Add(_right);
        Children.Add(_body);
        Children.Add(_planner);
        Wire();
        _model.Changed += Refresh;
        Refresh();
    }

    public EventsModel Model => _model;

    public EventPlannerView Planner => _planner;

    public Button ListButton => _showList;

    public Button PlannerButton => _showPlanner;

    public Button AddRatesButton => _addRates;

    public TextBlock Active => _active;

    public TextBox CompoundBox => _compound;

    public Border ListSection { get; }

    public Border AddSection { get; }

    public Border HeadSection { get; }

    public Border TabsSection { get; }

    public GmTabs Tabs { get; }

    public IReadOnlyList<Button> EventButtons => _events.Children.OfType<Button>().ToList();

    public IReadOnlyList<Button> ReadyButtons => _ready.Children.OfType<Button>().ToList();

    public Button OwnButton => _own;

    public Button StartButton => _start;

    public Button StopButton => _stop;

    public Button ByDateButton => _byDate;

    public Button SaveButton => _saves[0];

    public TextBox NameBox => _name;

    public TextBox FromBox => _from;

    public TextBox ExpBox => _exp;

    public TextBox StartMessageBox => _startMessage;

    public TextBlock Status => _status;

    public TextBlock State => _state;

    public IReadOnlyList<Button> LookButtons => _places.Children.OfType<StackPanel>().SelectMany(place => place.Children.OfType<WrapPanel>()).SelectMany(row => row.Children.OfType<Button>()).ToList();

    public void Refresh()
    {
        _filling = true;
        try
        {
            var ready = _model.Data is not null && _model.Problem.Length == 0;
            _note.IsVisible = !ready;
            _note.Text = _model.Problem.Length > 0 ? _model.Problem : Loc.T(Str.DropsLoading);
            _body.IsVisible = ready && !_model.PlannerOpen;
            _planner.IsVisible = ready && _model.PlannerOpen;
            _showList.IsVisible = _showPlanner.IsVisible = _active.IsVisible = ready;
            _showList.IsEnabled = _model.PlannerOpen;
            _showPlanner.IsEnabled = !_model.PlannerOpen;
            _active.Text = _model.ActiveRatesText();
            _active.Foreground = _model.ActiveBoost() == EventBoost.None ? Tokens.TextSecondary : Tokens.Success;
            if (_model.PlannerOpen) _shown = null;
            if (!ready || _model.PlannerOpen) return;
            ShowEvents();
            _right.IsVisible = _model.Selected is not null;
            if (_model.Selected is not { } item) return;
            ShowKind(item);
            var running = _model.IsRunning(item);
            _state.Text = _model.StateOf(item);
            _state.Foreground = running ? Tokens.Success : Tokens.TextSecondary;
            _start.IsVisible = item.Switch != EventSwitch.On && !running;
            _stop.IsVisible = item.Switch != EventSwitch.Off;
            _byDate.IsVisible = item.Switch != EventSwitch.ByDate;
            foreach (var button in new[] { _start, _stop, _byDate, _remove }) button.IsEnabled = !_model.Busy;
            _status.Text = _model.Busy ? Loc.T(Str.EventsWorking) : _model.Status;
            _status.IsVisible = _status.Text.Length > 0;
            _status.Foreground = _model.Busy ? Tokens.TextSecondary : _model.StatusIsProblem ? Tokens.Warning : Tokens.Success;
            if (ReferenceEquals(item, _shown)) return;
            if (_shown?.Id != item.Id) Fill(item);
            _shown = item;
            ShowPeople(item);
            ShowMonsters(item);
            ShowDrops(item);
            ShowPlaces(item);
            ShowPacks(item);
        }
        finally
        {
            _filling = false;
        }
    }

    private void ShowKind(ServerEvent item)
    {
        var plain = new[] { Loc.T(Str.EventsTabPeople), Loc.T(Str.DropsMonsters), Loc.T(Str.DropsTitle), Loc.T(Str.EventsTabLooks) };
        foreach (var title in plain) Tabs.Chip(title).IsVisible = !item.IsRateEvent;
        if (item.IsRateEvent && plain.Contains(Tabs.Current, StringComparer.Ordinal)) Tabs.Show(Loc.T(Str.EventsTabRates));
    }

    private static TextBlock Text() => new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };

    private static TextBlock Title(Str text) => new() { Text = Loc.T(text), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 2) };

    private static string Number(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    private static Button Wide(string text)
    {
        var button = GmKit.Plain(text);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        return button;
    }

    private static Grid Row(Control left, params Button[] buttons)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(left);
        var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        side.Children.AddRange(buttons);
        Grid.SetColumn(side, 1);
        grid.Children.Add(side);
        return grid;
    }

    private Button Save()
    {
        var button = GmKit.Plain(Loc.T(Str.ChannelMaintenancePageSave), primary: true);
        button.Click += (_, _) => Apply();
        _saves.Add(button);
        return button;
    }

    private void ShowEvents()
    {
        _events.Children.Clear();
        if (_model.Events.Count == 0) _events.Children.Add(GmKit.Hint(Loc.T(Str.EventsNone)));
        foreach (var item in _model.Events)
        {
            var chosen = item.Id == _model.SelectedId;
            var button = Wide(string.Empty);
            button.Height = double.NaN;
            button.Padding = new Thickness(10, 5);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.BorderBrush = chosen ? Tokens.Accent : Tokens.BorderSubtle;
            button.BorderThickness = new Thickness(chosen ? 2 : 1);
            button.Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = item.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = _model.StateOf(item), FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Foreground = _model.IsRunning(item) ? Tokens.Success : Tokens.TextMuted },
                    new TextBlock { Text = EventsModel.RatesText(item.Boost), FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary, IsVisible = EventsModel.RatesText(item.Boost).Length > 0 },
                },
            };
            button.Click += (_, _) => _model.Choose(item.Id);
            _events.Children.Add(button);
        }

        _ready.Children.Clear();
        foreach (var kind in _model.ReadyKinds())
        {
            var button = Wide(EventsModel.KindName(kind));
            button.Click += (_, _) => _model.AddReady(kind);
            _ready.Children.Add(button);
        }
    }

    private void Fill(ServerEvent item)
    {
        _name.Text = item.Name;
        _from.Text = item.From is { } from ? DropsModel.Text(from) : string.Empty;
        _until.Text = item.Until is { } until ? DropsModel.Text(until) : string.Empty;
        _everyYear.IsChecked = item.EveryYear;
        (_exp.Text, _tm.Text, _galder.Text, _drop.Text) = (Number(item.Boost.Exp), Number(item.Boost.Tm), Number(item.Boost.Galder), Number(item.Boost.Drop));
        (_compound.Text, _maturing.Text, _refine.Text, _spot.Text) = (Number(item.Boost.Compound), Number(item.Boost.Maturing), Number(item.Boost.Refine), Number(item.Boost.Spot));
        (_startMessage.Text, _endMessage.Text) = (item.StartMessage, item.EndMessage);
        _remind.Text = item.RemindMinutes.ToString(CultureInfo.InvariantCulture);
        (_guestOn, _monsterOn, _monsterType) = (0, 0, 0);
        ResetPickers();
        ShowStanders();
    }

    private void ResetPickers()
    {
        _guestMap.Content = new CatalogPicker(FindMaps, choice =>
        {
            _guestOn = (int)choice.Id;
            ShowStanders();
        }, string.Empty);
        _monsterMap.Content = new CatalogPicker(FindMaps, choice => _monsterOn = (int)choice.Id, string.Empty);
        _monsterKind.Content = new CatalogPicker(FindMonsters, choice => _monsterType = (int)choice.Id, string.Empty);
    }

    private List<CatalogChoice> FindMaps(string text) => _model.Data?.Drops.Catalog.FindMaps(text).Select(map => new CatalogChoice(map.Id, map.Name)).ToList() ?? [];

    private List<CatalogChoice> FindMonsters(string text) => _model.Data?.Drops.Catalog.FindMonsters(text, 0, int.MaxValue, null).Take(CatalogPicker.MaximumResults).Select(monster => new CatalogChoice(monster.Type, monster.Name + " · " + Loc.F(Str.DropsLevel, monster.Level.ToString(CultureInfo.InvariantCulture)))).ToList() ?? [];

    private void ShowStanders()
    {
        _choices = _guestOn == 0 ? [] : _model.StandersOn(_guestOn);
        _standers.ItemsSource = _choices.Select(stander => _model.NpcName(stander.Type)).ToList();
        _standers.SelectedIndex = _choices.Count > 0 ? 0 : -1;
    }

    private void ShowPeople(ServerEvent item)
    {
        _people.Children.Clear();
        foreach (var person in item.People) _people.Children.Add(PersonRow(person.Type, _model.MapName(person.Map), _model.QuestNames(person), () => _model.Edit(old => old with { People = old.People.Where(other => !ReferenceEquals(other, person)).ToList() })));
        foreach (var guest in item.Guests)
        {
            var type = _model.Data?.Standers.FirstOrDefault(stander => stander.Map == guest.Map && stander.Point == guest.Point)?.Type ?? 0;
            _people.Children.Add(PersonRow(type, _model.MapName(guest.Map), Loc.T(Str.EventsGuestOnly), () => _model.Edit(old => old with { Guests = old.Guests.Where(other => other != guest).ToList() })));
        }

        if (_people.Children.Count == 0) _people.Children.Add(GmKit.Hint(Loc.T(Str.EventsNobody)));
        ShowStanders();
    }

    private Grid PersonRow(int type, string where, string detail, Action take) => PictureRow(_model.NpcArt(type), 46, _model.NpcName(type), detail.Length > 0 ? where + " · " + detail : where, take);

    private Grid PictureRow(GmArt? art, double side, string name, string detail, Action take)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,8,*") };
        line.Children.Add(new GmPictureSlot(() => _model.Data?.Drops.Art, side, 1, art));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = name }, new TextBlock { Text = detail, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap } } };
        Grid.SetColumn(words, 2);
        line.Children.Add(words);
        var button = GmKit.Plain(Loc.T(Str.DropsTakeOut));
        button.Click += (_, _) => take();
        return Row(line, button);
    }

    private void ShowMonsters(ServerEvent item)
    {
        _monsters.Children.Clear();
        foreach (var monster in item.Monsters)
        {
            var known = _model.Data?.Drops.Catalog.Monsters.FirstOrDefault(entry => entry.Type == monster.Monster);
            var name = monster.Count.ToString(CultureInfo.InvariantCulture) + " × " + (known?.Name ?? "#" + monster.Monster.ToString(CultureInfo.InvariantCulture));
            var detail = _model.MapName(monster.Map) + (known is null ? string.Empty : " · " + Loc.F(Str.DropsLevel, known.Level.ToString(CultureInfo.InvariantCulture)));
            _monsters.Children.Add(PictureRow(known is { Picture.Length: > 0 } ? GmArt.Sprite(known.Picture) : null, 46, name, detail, () => _model.Edit(old => old with { Monsters = old.Monsters.Where(other => !ReferenceEquals(other, monster)).ToList() })));
        }

        if (item.Monsters.Count == 0) _monsters.Children.Add(GmKit.Hint(Loc.T(Str.EventsNoMonsters)));
    }

    private void ShowDrops(ServerEvent item)
    {
        _drops.Children.Clear();
        if (_model.Data is not { } data) return;
        var names = new DropsModel(_model.DropsOfSelected());
        names.Show(data.Drops);
        foreach (var rule in item.Drops) _drops.Children.Add(PictureRow(names.ItemArt(rule.Item), 26, names.ItemName(rule.Item), names.DescribePlace(rule), () => _model.Edit(old => old with { Drops = old.Drops.Where(other => !ReferenceEquals(other, rule)).ToList() })));
        if (item.Drops.Count == 0) _drops.Children.Add(GmKit.Hint(Loc.T(Str.EventsNoDrops)));
    }

    private void ShowPlaces(ServerEvent item)
    {
        _places.Children.Clear();
        if (_model.Data is not { } data) return;
        foreach (var place in data.Places)
        {
            var worn = item.Looks.FirstOrDefault(look => look.Map == place.Map)?.File ?? string.Empty;
            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var look in place.Looks.Prepend(string.Empty))
            {
                var chosen = string.Equals(look, worn, StringComparison.OrdinalIgnoreCase);
                var picture = new Image { Width = PictureSide, Height = PictureSide, Stretch = Stretch.Uniform };
                var missing = new TextBlock { Text = Loc.T(Str.EventsNoPicture), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
                var frame = new Border { BorderThickness = new Thickness(2), BorderBrush = chosen ? Tokens.Accent : Tokens.BorderSubtle, Child = new Grid { Width = PictureSide, Height = PictureSide, Background = Tokens.Surface2, Children = { missing, picture } } };
                _ = ShowPictureAsync(picture, missing, data.ClientFolder, look.Length > 0 ? look : tPoseidon.Hosting.Events.EventDressing.BaseOf(place.Looks[0]));
                var button = new Button { Padding = new Thickness(6), Margin = new Thickness(0, 0, 4, 8), Content = new StackPanel { Spacing = 4, Children = { frame, new TextBlock { Text = EventsModel.LookName(look), TextAlignment = TextAlignment.Center, Width = PictureSide, TextWrapping = TextWrapping.Wrap, FontWeight = chosen ? FontWeight.SemiBold : FontWeight.Normal } } } };
                button.Classes.Add("flat");
                button.Click += async (_, _) =>
                {
                    if (!_model.Busy) await _model.WearAsync(place.Map, look).ConfigureAwait(true);
                };
                row.Children.Add(button);
            }

            _places.Children.Add(new StackPanel { Spacing = 4, Children = { new TextBlock { Text = place.Name, FontWeight = FontWeight.SemiBold }, row } });
        }

        if (data.Places.Count == 0) _places.Children.Add(GmKit.Hint(Loc.T(Str.EventsNoLooks)));
    }

    private static async Task ShowPictureAsync(Image image, TextBlock missing, string client, string look)
    {
        if (client.Length > 0 && await Task.Run(() => ClientSprites.LoadMinimap(client, look)).ConfigureAwait(true) is { } picture) image.Source = GmBitmaps.Of(picture);
        else missing.IsVisible = true;
    }

    private void ShowPacks(ServerEvent item)
    {
        _packs.Children.Clear();
        foreach (var pack in _model.Packs)
        {
            var box = new CheckBox { Content = pack.Name, IsChecked = item.Packs.Contains(pack.Id) };
            box.IsCheckedChanged += async (_, _) =>
            {
                if (!_filling) await _model.UsePackAsync(pack.Id, box.IsChecked == true).ConfigureAwait(true);
            };
            _packs.Children.Add(box);
        }

        _noPacks.IsVisible = _model.Packs.Count == 0;
    }

    private void Wire()
    {
        _own.Click += (_, _) => _model.AddEmpty();
        _addRates.Click += (_, _) =>
        {
            if (_model.AddRates()) Tabs.Show(Loc.T(Str.EventsTabRates));
        };
        _showList.Click += (_, _) => _model.OpenPlanner(false);
        _showPlanner.Click += (_, _) => _model.OpenPlanner(true);
        _start.Click += async (_, _) => await SwitchAsync(EventSwitch.On).ConfigureAwait(true);
        _stop.Click += async (_, _) => await SwitchAsync(EventSwitch.Off).ConfigureAwait(true);
        _byDate.Click += async (_, _) => await SwitchAsync(EventSwitch.ByDate).ConfigureAwait(true);
        _remove.Click += async (_, _) =>
        {
            if (_model.Selected is { } item && (_owner is null || await AskWindow.ConfirmAsync(_owner, Loc.F(Str.EventsRemoveQuestion, item.Name), Loc.T(Str.EventsRemoveDetail), Loc.T(Str.EventsRemove)).ConfigureAwait(true))) await _model.RemoveAsync().ConfigureAwait(true);
        };
        _addGuest.Click += (_, _) =>
        {
            if (_standers.SelectedIndex < 0 || _standers.SelectedIndex >= _choices.Count)
            {
                _model.Say(Loc.T(Str.EventsPickNpc), problem: true);
                return;
            }

            var stander = _choices[_standers.SelectedIndex];
            _model.Edit(old => old with { Guests = [.. old.Guests, new EventGuest(stander.Map, stander.Point)] });
        };
        _addMonster.Click += (_, _) =>
        {
            if (_monsterOn == 0 || _monsterType == 0) _model.Say(Loc.T(Str.EventsPickMonster), problem: true);
            else if (!int.TryParse(_monsterCount.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count is < 1 or > EventMonster.MaxCount) _model.Say(Loc.F(Str.DropsBadCount, EventMonster.MaxCount.ToString(CultureInfo.InvariantCulture)), problem: true);
            else _model.Edit(old => old with { Monsters = [.. old.Monsters, new EventMonster(_monsterOn, _monsterType, count)] });
        };
        _editDrops.Click += (_, _) => OpenDrops();
    }

    public Window? OpenDrops()
    {
        if (_model.Selected is not { } item) return null;
        var model = new DropsModel(_model.DropsOfSelected());
        var window = new GameWindow { Title = Loc.F(Str.EventsDropsOf, item.Name), Width = 1080, Height = 860, MinWidth = 760, MinHeight = 480, WindowStartupLocation = WindowStartupLocation.CenterOwner, Icon = PanelAssets.WindowIcon(), Content = new ScrollViewer { Padding = new Thickness(12), Content = new DropsPage(model) } };
        window.Opened += async (_, _) => await model.LoadAsync().ConfigureAwait(true);
        if (_owner is { } owner) window.Show(owner);
        else window.Show();
        return window;
    }

    private async Task SwitchAsync(EventSwitch to)
    {
        if (Apply()) await _model.SwitchAsync(to).ConfigureAwait(true);
    }

    private bool Apply()
    {
        var name = _name.Text?.Trim() ?? string.Empty;
        if (name.Length is 0 or > ServerEvent.MaxName) return _model.Say(Loc.F(Str.EventsBadName, ServerEvent.MaxName.ToString(CultureInfo.InvariantCulture)), problem: true);
        if (!DropsPage.TryDate(_from.Text, out var from) || !DropsPage.TryDate(_until.Text, out var until) || (from is not null && until is not null && from >= until)) return _model.Say(Loc.T(Str.DropsBadDate), problem: true);
        var boosts = new double[8];
        foreach (var (box, at) in new[] { _exp, _tm, _galder, _drop, _compound, _maturing, _refine, _spot }.Select((box, at) => (box, at)))
        {
            if (!double.TryParse((box.Text ?? string.Empty).Replace(',', '.').Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out boosts[at]) || boosts[at] > EventBoost.Most) return _model.Say(Loc.F(Str.EventsBadBonus, EventBoost.Most.ToString(CultureInfo.InvariantCulture)), problem: true);
        }

        var (opening, closing) = (Line(_startMessage), Line(_endMessage));
        if (opening.Length > ServerEvent.MaxMessage || closing.Length > ServerEvent.MaxMessage) return _model.Say(Loc.F(Str.EventsBadMessage, ServerEvent.MaxMessage.ToString(CultureInfo.InvariantCulture)), problem: true);
        if (!int.TryParse(_remind.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var remind) || remind > 1440) return _model.Say(Loc.T(Str.EventsBadRemind), problem: true);
        return _model.Edit(old => old with { Name = name, From = from, Until = until, EveryYear = _everyYear.IsChecked == true, Boost = new EventBoost(boosts[0], boosts[1], boosts[2], boosts[3]) { Compound = boosts[4], Maturing = boosts[5], Refine = boosts[6], Spot = boosts[7] }, StartMessage = opening, EndMessage = closing, RemindMinutes = remind });
    }

    private static string Line(TextBox box) => (box.Text ?? string.Empty).ReplaceLineEndings(" ").Trim();
}
