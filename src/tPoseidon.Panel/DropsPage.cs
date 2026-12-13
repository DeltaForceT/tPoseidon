using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public sealed class DropsPage : StackPanel
{
    private static readonly string[] DateForms = ["yyyy-MM-dd HH:mm", "yyyy-MM-dd H:mm", "yyyy-MM-dd"];

    private readonly DropsModel _model;
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("250,12,*") };
    private readonly TextBox _mapSearch = GmKit.Box(Loc.T(Str.GmPickersSearchMaps), 220);
    private readonly ListBox _maps = List(560);
    private readonly RadioButton _monsters = new() { Content = Loc.T(Str.DropsMonsters), GroupName = "drops" };
    private readonly RadioButton _digging = new() { Content = Loc.T(Str.DropsDigging), GroupName = "drops" };
    private readonly TextBlock _noDigging = GmKit.Hint(Loc.T(Str.DropsNoDigging));
    private readonly ListBox _who = List(178);
    private readonly StackPanel _rows = new() { Spacing = 2 };
    private readonly TextBlock _empty = GmKit.Hint(string.Empty);
    private readonly TextBlock _formTitle = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _itemSearch = GmKit.Box(Loc.T(Str.GmPickersSearchItems), 260);
    private readonly ListBox _items = List(170);
    private readonly Control _itemPick;
    private readonly TextBox _chance = GmKit.Box(string.Empty, 70, "5");
    private readonly TextBox _count = GmKit.Box(string.Empty, 60, "1");
    private readonly Control _countField;
    private readonly TextBox _from = GmKit.Box("2026-10-25 18:00", 130);
    private readonly TextBox _until = GmKit.Box("2026-11-02 06:00", 130);
    private readonly CheckBox _everyMap = new() { Content = Loc.T(Str.DropsOnEveryMap) };
    private readonly Button _apply = GmKit.Plain(Loc.T(Str.DropsAdd), primary: true);
    private readonly Button _cancel = GmKit.Plain(Loc.T(Str.DropsCancel));
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly StackPanel _all = new() { Spacing = 2 };
    private DropRow? _shown;
    private bool _filling;

    public DropsPage(DropsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
        Children.Add(_note);
        _maps.ItemTemplate = new FuncDataTemplate<CatalogMap>((map, _) => new TextBlock { Text = map is null ? string.Empty : $"{map.Name} ({map.Id})", TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 2) }, false);
        _who.ItemTemplate = new FuncDataTemplate<MonsterChoice>((choice, _) => choice is null ? new Avalonia.Controls.Panel() : MonsterCard(choice), false);
        _who.ItemsPanel = new FuncTemplate<Avalonia.Controls.Panel?>(() => new WrapPanel());
        _items.ItemTemplate = new FuncDataTemplate<ItemName>((item, _) => item is null ? new Avalonia.Controls.Panel() : ItemLine(item.Id, $"{item.Name} · {item.Id}"), false);
        MapSection = GmKit.Section(Loc.T(Str.DropsWhere), null, _mapSearch, _maps);
        _body.Children.Add(MapSection);
        WhoSection = GmKit.Section(Loc.T(Str.DropsWho), null, GmKit.Line(_monsters, _digging), _noDigging, _who);
        RowsSection = GmKit.Section(Loc.T(Str.DropsWhat), Loc.T(Str.DropsWhatNote), _empty, new ScrollViewer { MaxHeight = 330, Content = _rows });
        _itemPick = new StackPanel { Spacing = 4, Children = { _itemSearch, _items } };
        _countField = GmKit.Field(Loc.T(Str.DropsCount), _count);
        FormSection = GmKit.Section(
            Loc.T(Str.DropsAddTitle),
            null,
            _formTitle,
            _itemPick,
            GmKit.Line(GmKit.Field(Loc.T(Str.DropsChance), _chance), _countField, GmKit.Field(Loc.T(Str.DropsFrom), _from), GmKit.Field(Loc.T(Str.DropsUntil), _until)),
            _everyMap,
            GmKit.Line(_apply, _cancel),
            _status);
        var right = new StackPanel { Spacing = 10, Children = { WhoSection, RowsSection, FormSection } };
        Grid.SetColumn(right, 2);
        _body.Children.Add(right);
        Children.Add(_body);
        AllSection = GmKit.Section(Loc.T(Str.DropsAll), Loc.T(Str.DropsAllNote), _all);
        Children.Add(AllSection);
        _monsters.Margin = new Thickness(0, 0, 16, 4);
        _itemSearch.HorizontalAlignment = HorizontalAlignment.Left;
        foreach (var list in new[] { _maps, _who, _items }) ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        Wire();
        _model.Changed += Refresh;
        Refresh();
    }

    public DropsModel Model => _model;

    public Border MapSection { get; }

    public Border WhoSection { get; }

    public Border RowsSection { get; }

    public Border FormSection { get; }

    public Border AllSection { get; }

    public ListBox MapList => _maps;

    public TextBox MapSearch => _mapSearch;

    public ListBox MonsterList => _who;

    public TextBox ItemSearch => _itemSearch;

    public ListBox ItemList => _items;

    public TextBox ChanceBox => _chance;

    public TextBox CountBox => _count;

    public TextBox FromBox => _from;

    public Button ApplyButton => _apply;

    public RadioButton DiggingChoice => _digging;

    public TextBlock Status => _status;

    public IReadOnlyList<Button> RowButtons => _rows.Children.OfType<Border>().SelectMany(row => ((Grid)row.Child!).Children.OfType<StackPanel>().SelectMany(line => line.Children.OfType<Button>())).ToList();

    public static bool TryDate(string? text, out DateTime? date)
    {
        date = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!DateTime.TryParseExact(text.Trim(), DateForms, CultureInfo.InvariantCulture, DateTimeStyles.None, out var found)) return false;
        date = found;
        return true;
    }

    public void Refresh()
    {
        _filling = true;
        try
        {
            var ready = _model.Data is not null;
            _note.IsVisible = !ready;
            _note.Text = _model.Problem.Length > 0 ? _model.Problem : Loc.T(Str.DropsLoading);
            _body.IsVisible = AllSection.IsVisible = ready;
            if (!ready) return;
            ShowMaps();
            var digging = _model.Source == ZoneDropSource.Drilling;
            _digging.IsEnabled = _model.CanDig;
            _noDigging.IsVisible = !_model.CanDig;
            _digging.IsChecked = digging;
            _monsters.IsChecked = !digging;
            _who.IsVisible = !digging;
            var choices = _model.Monsters().Select(monster => new MonsterChoice((int)monster.Type, monster)).Prepend(new MonsterChoice(DropsModel.EveryMonster, null)).ToList();
            if (_who.ItemsSource is not List<MonsterChoice> shown || !shown.SequenceEqual(choices)) _who.ItemsSource = choices;
            _who.SelectedIndex = choices.FindIndex(choice => choice.Type == _model.Monster);
            ShowRows(digging);
            ShowForm(digging);
            _all.Children.Clear();
            foreach (var rule in _model.Rules) _all.Children.Add(RuleLine(rule));
            AllSection.IsVisible = _model.Rules.Count > 0;
            _status.Text = _model.Status;
            _status.Foreground = _model.StatusIsProblem ? Tokens.Warning : Tokens.Success;
        }
        finally
        {
            _filling = false;
        }
    }

    private static ListBox List(double height) => new() { Height = height, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody };

    private void ShowMaps()
    {
        var maps = _model.Maps(_mapSearch.Text ?? string.Empty);
        if (_maps.ItemsSource is not IReadOnlyList<CatalogMap> shown || !shown.SequenceEqual(maps)) _maps.ItemsSource = maps;
        _maps.SelectedItem = maps.FirstOrDefault(map => map.Id == _model.Map?.Id);
    }

    private void ShowRows(bool digging)
    {
        var rows = _model.Rows();
        _rows.Children.Clear();
        foreach (var row in rows) _rows.Children.Add(RowLine(row));
        _empty.IsVisible = rows.Count == 0;
        _empty.Text = Loc.T(!digging && _model.Monster == DropsModel.EveryMonster ? Str.DropsPickMonster : Str.DropsNothing);
    }

    private void ShowForm(bool digging)
    {
        var row = _model.Editing;
        _itemPick.IsVisible = row is null;
        _cancel.IsVisible = row is not null;
        _countField.IsVisible = !digging;
        _apply.Content = Loc.T(row is null ? Str.DropsAdd : Str.DropsSave);
        var who = digging ? Loc.T(Str.DropsDigging) : (_who.SelectedItem as MonsterChoice)?.Name ?? string.Empty;
        _formTitle.Text = row is null ? Loc.F(Str.DropsAddTo, who, _model.Map?.Name) : Loc.F(Str.DropsChangeItem, row.Name, who, _model.Map?.Name);
        if (ReferenceEquals(row, _shown)) return;
        _shown = row;
        if (row is null) return;
        _chance.Text = (row.Rule?.Chance ?? Math.Round((row.Original ?? 0) * 100, 3)).ToString(CultureInfo.CurrentCulture);
        _count.Text = (row.Rule?.Count ?? 1).ToString(CultureInfo.InvariantCulture);
        _from.Text = row.Rule?.From is { } from ? DropsModel.Text(from) : string.Empty;
        _until.Text = row.Rule?.Until is { } until ? DropsModel.Text(until) : string.Empty;
        _everyMap.IsChecked = row.Rule is { Maps.Count: 0 };
    }

    private StackPanel ItemLine(int item, string text) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        Children = { new GmPictureSlot(() => _model.Data?.Art, GmPicker.IconRowBox, 1, _model.ItemArt(item)), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } },
    };

    private StackPanel MonsterCard(MonsterChoice choice)
    {
        var art = choice.Monster is { Picture.Length: > 0 } monster ? GmArt.Sprite(monster.Picture) : null;
        return new StackPanel
        {
            Width = 104,
            Spacing = 2,
            Children =
            {
                new GmPictureSlot(() => _model.Data?.Art, 84, 1, art) { HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = choice.Name, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Tokens.FontSizeCaption },
                new TextBlock { Text = choice.Monster is { } known ? Loc.F(Str.DropsLevel, known.Level.ToString(CultureInfo.InvariantCulture)) : string.Empty, TextAlignment = TextAlignment.Center, Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption },
            },
        };
    }

    private Border RowLine(DropRow row)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var name = ItemLine(row.Item, row.Name);
        grid.Children.Add(name);
        var chance = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
        if (row.Original is { } original) chance.Children.Add(new TextBlock { Text = DropsModel.ChanceText(original), Foreground = row.Rule is null ? Tokens.TextPrimary : Tokens.TextMuted, TextDecorations = row.Rule is null ? null : TextDecorations.Strikethrough });
        if (row.Rule is { } rule)
        {
            var text = row.IsOff ? Loc.T(Str.DropsOff) : DropsModel.ChanceText(rule.Chance / 100) + (rule.Count > 1 ? " · ×" + rule.Count.ToString(CultureInfo.InvariantCulture) : string.Empty);
            chance.Children.Add(new TextBlock { Text = text + DropsModel.Dates(rule), Foreground = row.IsOff ? Tokens.Warning : Tokens.Success, FontWeight = FontWeight.SemiBold });
        }

        Grid.SetColumn(chance, 1);
        grid.Children.Add(chance);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var change = GmKit.Plain(Loc.T(Str.DropsChange));
        change.Click += (_, _) => _model.Edit(row);
        buttons.Children.Add(change);
        var other = GmKit.Plain(Loc.T(row.Rule is null ? Str.DropsTurnOff : row.Rule.ReplacesOriginal ? Str.DropsPutBack : Str.DropsTakeOut));
        other.Click += (_, _) =>
        {
            if (row.Rule is { } mine) _model.TakeOut(mine);
            else _model.TurnOff(row);
        };
        buttons.Children.Add(other);
        Grid.SetColumn(buttons, 2);
        grid.Children.Add(buttons);
        return new Border { Child = grid, Padding = new Thickness(4, 1), CornerRadius = new CornerRadius(4), Background = row.Rule is null ? Brushes.Transparent : row.IsOff ? Tokens.WarningTint : Tokens.SuccessTint };
    }

    private Grid RuleLine(ZoneDropRule rule)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(ItemLine(rule.Item, _model.Describe(rule)));
        var take = GmKit.Plain(Loc.T(rule.ReplacesOriginal ? Str.DropsPutBack : Str.DropsTakeOut));
        take.VerticalAlignment = VerticalAlignment.Center;
        take.Click += (_, _) => _model.TakeOut(rule);
        Grid.SetColumn(take, 1);
        grid.Children.Add(take);
        return grid;
    }

    private void Wire()
    {
        _mapSearch.TextChanged += (_, _) =>
        {
            if (_filling) return;
            _filling = true;
            ShowMaps();
            _filling = false;
        };
        _maps.SelectionChanged += (_, _) =>
        {
            if (!_filling && _maps.SelectedItem is CatalogMap map) _model.ChooseMap(map.Id);
        };
        _digging.IsCheckedChanged += (_, _) =>
        {
            if (!_filling) _model.ChooseSource(_digging.IsChecked == true ? ZoneDropSource.Drilling : ZoneDropSource.Monsters);
        };
        _who.SelectionChanged += (_, _) =>
        {
            if (!_filling && _who.SelectedItem is MonsterChoice choice) _model.ChooseMonster(choice.Type);
        };
        _itemSearch.TextChanged += (_, _) => _items.ItemsSource = string.IsNullOrWhiteSpace(_itemSearch.Text) ? [] : _model.FindItems(_itemSearch.Text);
        _cancel.Click += (_, _) => _model.Edit(null);
        _apply.Click += (_, _) => Apply();
    }

    private void Apply()
    {
        if (_model.Editing is null && _items.SelectedItem is not ItemName)
        {
            _model.Say(Loc.T(Str.DropsPickItem), problem: true);
            return;
        }

        var number = (_chance.Text ?? string.Empty).Replace('%', ' ').Replace(',', '.').Trim();
        if (!double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var chance) || chance is < 0 or > 100)
        {
            _model.Say(Loc.T(Str.DropsBadChance), problem: true);
            return;
        }

        if (!int.TryParse(_count.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count is < 1 or > ZoneDropRule.MaxCount)
        {
            _model.Say(Loc.F(Str.DropsBadCount, ZoneDropRule.MaxCount.ToString(CultureInfo.InvariantCulture)), problem: true);
            return;
        }

        if (!TryDate(_from.Text, out var from) || !TryDate(_until.Text, out var until) || (from is not null && until is not null && from >= until))
        {
            _model.Say(Loc.T(Str.DropsBadDate), problem: true);
            return;
        }

        _model.Apply(new DropWish((_items.SelectedItem as ItemName)?.Id ?? 0, count, chance, _everyMap.IsChecked == true, from, until));
    }

    private sealed record MonsterChoice(int Type, CatalogMonster? Monster)
    {
        public string Name => Monster?.Name ?? Loc.T(Str.DropsEveryMonster);
    }
}
