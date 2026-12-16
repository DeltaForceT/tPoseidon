using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public sealed class DropEditorView : StackPanel
{
    private static readonly string[] DateForms = ["yyyy-MM-dd HH:mm", "yyyy-MM-dd H:mm", "yyyy-MM-dd"];

    private readonly DropsModel _model;
    private readonly StackPanel _rows = new() { Spacing = 2 };
    private readonly TextBlock _empty = GmKit.Hint(string.Empty);
    private readonly TextBlock _formTitle = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _itemSearch = GmKit.Box(Loc.T(Str.GmPickersSearchItems), 260);
    private readonly ListBox _items = new() { Height = 170, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody };
    private readonly Control _itemPick;
    private readonly TextBox _chance = GmKit.Box(string.Empty, 70, "5");
    private readonly TextBox _count = GmKit.Box(string.Empty, 60, "1");
    private readonly Control _countField;
    private readonly TextBox _from = GmKit.Box("2026-10-25 18:00", 130);
    private readonly TextBox _until = GmKit.Box("2026-11-02 06:00", 130);
    private readonly CheckBox _everyMap = new() { Content = Loc.T(Str.DropsOnEveryMap) };
    private readonly ComboBox _mapChoice = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260 };
    private readonly Control _mapField;
    private readonly Button _apply = GmKit.Plain(Loc.T(Str.DropsAdd), primary: true);
    private readonly Button _cancel = GmKit.Plain(Loc.T(Str.DropsCancel));
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private DropRow? _shown;
    private bool _filling;
    private IReadOnlyList<MapChoice> _mapChoices = [];

    public DropEditorView(DropsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
        _items.ItemTemplate = new FuncDataTemplate<ItemName>((item, _) => item is null ? new Avalonia.Controls.Panel() : ItemLine(item.Id, $"{item.Name} · {item.Id}"), false);
        ScrollViewer.SetHorizontalScrollBarVisibility(_items, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        RowsSection = GmKit.Section(Loc.T(Str.DropsWhat), Loc.T(Str.DropsWhatNote), _empty, new ScrollViewer { MaxHeight = 330, Content = _rows });
        _itemPick = new StackPanel { Spacing = 4, Children = { _itemSearch, _items } };
        _countField = GmKit.Field(Loc.T(Str.DropsCount), _count);
        _mapField = GmKit.Field(Loc.T(Str.DropsWhereField), _mapChoice);
        FormSection = GmKit.Section(
            Loc.T(Str.DropsAddTitle),
            null,
            _formTitle,
            _itemPick,
            GmKit.Line(GmKit.Field(Loc.T(Str.DropsChance), _chance), _countField, GmKit.Field(Loc.T(Str.DropsFrom), _from), GmKit.Field(Loc.T(Str.DropsUntil), _until)),
            _mapField,
            _everyMap,
            GmKit.Line(_apply, _cancel),
            _status);
        _itemSearch.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(RowsSection);
        Children.Add(FormSection);
        Wire();
        _model.Changed += Refresh;
        Refresh();
    }

    public Border RowsSection { get; }

    public Border FormSection { get; }

    public DropsModel Model => _model;

    public TextBox ItemSearch => _itemSearch;

    public ListBox ItemList => _items;

    public TextBox ChanceBox => _chance;

    public TextBox CountBox => _count;

    public TextBox FromBox => _from;

    public Button ApplyButton => _apply;

    public ComboBox MapChoiceBox => _mapChoice;

    public TextBlock Status => _status;

    public TextBlock EmptyNote => _empty;

    public IReadOnlyList<Button> RowButtons => _rows.Children.OfType<Border>().SelectMany(row => ((Grid)row.Child!).Children.OfType<StackPanel>().SelectMany(line => line.Children.OfType<Button>())).ToList();

    public IReadOnlyList<Border> RowLines => _rows.Children.OfType<Border>().ToList();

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
            RowsSection.IsVisible = FormSection.IsVisible = ready;
            if (!ready) return;
            var digging = _model.Source == ZoneDropSource.Drilling;
            ShowRows();
            ShowMapChoice();
            ShowForm(digging);
            _status.Text = _model.Status;
            _status.Foreground = _model.StatusIsProblem ? Tokens.Warning : Tokens.Success;
        }
        finally
        {
            _filling = false;
        }
    }

    private void ShowRows()
    {
        var rows = _model.Rows();
        _rows.Children.Clear();
        foreach (var row in rows) _rows.Children.Add(RowLine(row));
        _empty.IsVisible = rows.Count == 0;
        _empty.Text = Loc.T(_model.NeedsMonster ? Str.DropsPickMonster : Str.DropsNothing);
    }

    private void ShowMapChoice()
    {
        var pinned = _model.IsPinnedMonster;
        _mapField.IsVisible = pinned && _model.Editing?.Rule is null;
        _everyMap.IsVisible = !pinned;
        if (!pinned) return;
        var choices = _model.MapsOfMonster().Select(map => new MapChoice(map.Id, map.Name + " (" + map.Id.ToString(CultureInfo.InvariantCulture) + ")")).Prepend(new MapChoice(0, Loc.T(Str.DropsEveryMap))).ToList();
        if (!_mapChoices.SequenceEqual(choices))
        {
            _mapChoices = choices;
            _mapChoice.ItemsSource = choices.Select(choice => choice.Text).ToList();
        }

        var at = _model.Map is { } map ? choices.FindIndex(choice => choice.Id == map.Id) : 0;
        _mapChoice.SelectedIndex = Math.Max(0, at);
    }

    private void ShowForm(bool digging)
    {
        var row = _model.Editing;
        _itemPick.IsVisible = row is null;
        _cancel.IsVisible = row is not null;
        _countField.IsVisible = !digging;
        _apply.Content = Loc.T(row is null ? Str.DropsAdd : Str.DropsSave);
        var where = _model.WhereName;
        _formTitle.Text = row is null ? Loc.F(Str.DropsAddTo, _model.WhoName, where) : Loc.F(Str.DropsChangeItem, row.Name, _model.WhoName, where);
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

    private Border RowLine(DropRow row)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var name = ItemLine(row.Item, row.Name);
        if (_model.IsPinnedMonster && row.Rule is { } scoped) name.Children.Add(new TextBlock { Text = _model.ScopeText(scoped), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center });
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

    private void Wire()
    {
        _itemSearch.TextChanged += (_, _) => _items.ItemsSource = string.IsNullOrWhiteSpace(_itemSearch.Text) ? [] : _model.FindItems(_itemSearch.Text);
        _cancel.Click += (_, _) => _model.Edit(null);
        _apply.Click += (_, _) => Apply();
        _mapChoice.SelectionChanged += (_, _) =>
        {
            if (_filling || !_model.IsPinnedMonster || _mapChoice.SelectedIndex < 0 || _mapChoice.SelectedIndex >= _mapChoices.Count) return;
            _model.ChooseMap(_mapChoices[_mapChoice.SelectedIndex].Id);
        };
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

    private sealed record MapChoice(int Id, string Text);
}
