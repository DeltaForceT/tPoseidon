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
    private readonly DropsModel _model;
    private readonly LoadOverlay _loading = new();
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("250,12,*") };
    private readonly TextBox _mapSearch = GmKit.Box(Loc.T(Str.GmPickersSearchMaps), 220);
    private readonly ListBox _maps = List(560);
    private readonly RadioButton _monsters = new() { Content = Loc.T(Str.DropsMonsters), GroupName = "drops" };
    private readonly RadioButton _digging = new() { Content = Loc.T(Str.DropsDigging), GroupName = "drops" };
    private readonly TextBlock _noDigging = GmKit.Hint(Loc.T(Str.DropsNoDigging));
    private readonly ListBox _who = List(178);
    private readonly DropEditorView _editor;
    private readonly StackPanel _all = new() { Spacing = 2 };
    private bool _filling;

    public DropsPage(DropsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
        _loading.Bind(LoadStatuses.Drops(model));
        Children.Add(_loading);
        _maps.ItemTemplate = new FuncDataTemplate<CatalogMap>((map, _) => new TextBlock { Text = map is null ? string.Empty : $"{map.Name} ({map.Id})", TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 2) }, false);
        _who.ItemTemplate = new FuncDataTemplate<MonsterChoice>((choice, _) => choice is null ? new Avalonia.Controls.Panel() : MonsterCard(choice), false);
        _who.ItemsPanel = new FuncTemplate<Avalonia.Controls.Panel?>(() => new WrapPanel());
        _editor = new DropEditorView(_model);
        MapSection = GmKit.Section(Loc.T(Str.DropsWhere), null, _mapSearch, _maps);
        _body.Children.Add(MapSection);
        WhoSection = GmKit.Section(Loc.T(Str.DropsWho), null, GmKit.Line(_monsters, _digging), _noDigging, _who);
        var right = new StackPanel { Spacing = 10, Children = { WhoSection, _editor } };
        Grid.SetColumn(right, 2);
        _body.Children.Add(right);
        Children.Add(_body);
        AllSection = GmKit.Section(Loc.T(Str.DropsAll), Loc.T(Str.DropsAllNote), _all);
        Children.Add(AllSection);
        _monsters.Margin = new Thickness(0, 0, 16, 4);
        foreach (var list in new[] { _maps, _who }) ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        Wire();
        _model.Changed += Refresh;
        Refresh();
    }

    public DropsModel Model => _model;

    public LoadOverlay Loading => _loading;

    public Border MapSection { get; }

    public Border WhoSection { get; }

    public Border RowsSection => _editor.RowsSection;

    public Border FormSection => _editor.FormSection;

    public Border AllSection { get; }

    public ListBox MapList => _maps;

    public TextBox MapSearch => _mapSearch;

    public ListBox MonsterList => _who;

    public TextBox ItemSearch => _editor.ItemSearch;

    public ListBox ItemList => _editor.ItemList;

    public TextBox ChanceBox => _editor.ChanceBox;

    public TextBox CountBox => _editor.CountBox;

    public TextBox FromBox => _editor.FromBox;

    public Button ApplyButton => _editor.ApplyButton;

    public RadioButton DiggingChoice => _digging;

    public TextBlock Status => _editor.Status;

    public IReadOnlyList<Button> RowButtons => _editor.RowButtons;

    public static bool TryDate(string? text, out DateTime? date) => DropEditorView.TryDate(text, out date);

    public void Refresh()
    {
        _filling = true;
        try
        {
            var ready = _model.Data is not null;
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
            _all.Children.Clear();
            foreach (var rule in _model.Rules) _all.Children.Add(RuleLine(rule));
            AllSection.IsVisible = _model.Rules.Count > 0;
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

    private Grid RuleLine(ZoneDropRule rule)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(new TextBlock { Text = _model.Describe(rule), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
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
    }

    private sealed record MonsterChoice(int Type, CatalogMonster? Monster)
    {
        public string Name => Monster?.Name ?? Loc.T(Str.DropsEveryMonster);
    }
}
