using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;
using Avalonia.Input;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapEdit;

namespace tPoseidon.Panel;

public sealed class MapPropertiesPanel : Border
{
    private readonly MapEditorModel _model;
    private readonly StackPanel _rows = new() { Spacing = 3 };
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _note = GmKit.Hint(Loc.T(MapStr.ReadOnlyNote));
    private readonly StackPanel _editors = new() { Spacing = 3, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _feedback = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly List<Action> _syncs = [];
    private readonly Dictionary<string, Control> _fields = [];
    private string? _editedKey;

    public MapPropertiesPanel(MapEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Background = Tokens.Surface1;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(10, 8);
        var heading = new TextBlock { Text = Loc.T(MapStr.PropertiesHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption };
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(heading);
        stack.Children.Add(_title);
        stack.Children.Add(_rows);
        stack.Children.Add(_editors);
        stack.Children.Add(_feedback);
        stack.Children.Add(_note);
        Child = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        _model.SelectionChanged += Refresh;
        _model.MapOpened += Refresh;
        _model.EditChanged += RefreshValues;
        Refresh();
    }

    public IReadOnlyDictionary<string, Control> Fields => _fields;

    public string FeedbackText => _feedback.Text ?? string.Empty;

    public IReadOnlyList<(string Label, string Value)> Shown { get; private set; } = [];

    public string TitleText => _title.Text ?? string.Empty;

    private void RefreshValues()
    {
        var item = _model.Selected;
        if (item is null || !string.Equals(_editedKey, item.Key, StringComparison.Ordinal))
        {
            Refresh();
            return;
        }

        FillRows(item);
        _title.Text = item.Label;
        foreach (var sync in _syncs) sync();
        _feedback.Text = _model.Refusal ?? string.Empty;
    }

    private void Refresh()
    {
        _editors.Children.Clear();
        _syncs.Clear();
        _fields.Clear();
        _feedback.Text = string.Empty;
        _editedKey = _model.Selected?.Key;
        FillRows(_model.Selected);
        if (_model.Selected is { } selected) BuildEditors(selected);
    }

    private void FillRows(SceneItem? item)
    {
        _rows.Children.Clear();
        if (item is null)
        {
            _title.Text = Loc.T(MapStr.NothingSelected);
            _title.FontWeight = FontWeight.Normal;
            _title.Foreground = Tokens.TextMuted;
            _title.TextWrapping = TextWrapping.Wrap;
            Shown = [];
            foreach (var problem in _model.GeneralProblems)
            {
                _rows.Children.Add(new TextBlock { Text = problem.Text, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Foreground = problem.IsError ? Tokens.Warning : Tokens.TextSecondary });
            }

            return;
        }

        _title.Text = item.Label;
        _title.FontWeight = FontWeight.SemiBold;
        _title.Foreground = Tokens.TextPrimary;
        _title.TextWrapping = TextWrapping.NoWrap;
        Shown = item.Properties.Select(property => (property.Label, property.Value)).ToList();
        if (item.Problem is { } problemText) _rows.Children.Add(new TextBlock { Text = Loc.F(MapStr.ProblemOn, problemText), FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Foreground = Tokens.Warning });
        foreach (var property in item.Properties)
        {
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("132,*") };
            line.Children.Add(new TextBlock { Text = property.Label, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top });
            var value = new TextBlock { Text = property.Value, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextPrimary };
            Grid.SetColumn(value, 1);
            line.Children.Add(value);
            _rows.Children.Add(line);
        }
    }

    private void BuildEditors(SceneItem item)
    {
        var session = _model.Session;
        if (session is null) return;
        var key = item.EditKey.Length > 0 ? item.EditKey : item.Key;
        switch (item.Kind)
        {
            case MapObjectKind.Npc when session.NpcOf(key) is not null:
                Number("cellx", MapStr.EditCellX, () => ZoneGeometry.CellOf(session.NpcOf(key)!.X), value => new SetNpcCommand(key, CellX: value));
                Number("celly", MapStr.EditCellY, () => ZoneGeometry.CellOf(session.NpcOf(key)!.Y), value => new SetNpcCommand(key, CellY: value));
                Number("type", MapStr.EditNpcType, () => session.NpcOf(key)!.Type, value => new SetNpcCommand(key, Type: value));
                Number("facing", MapStr.EditFacing, () => session.NpcOf(key)!.Facing, value => new SetNpcCommand(key, Facing: value));
                Toggle("thirdeye", MapStr.EditThirdEye, () => session.NpcOf(key)!.ThirdEyeOnly, value => new SetNpcCommand(key, ThirdEye: value));
                break;
            case MapObjectKind.Point when session.PointOf(key) is not null:
                Number("cellx", MapStr.EditCellX, () => ZoneGeometry.CellOf(session.PointOf(key)!.X), value => new SetPointCommand(key, CellX: value));
                Number("celly", MapStr.EditCellY, () => ZoneGeometry.CellOf(session.PointOf(key)!.Y), value => new SetPointCommand(key, CellY: value));
                Number("type", MapStr.EditPointType, () => session.PointOf(key)!.Type, value => new SetPointCommand(key, Type: value));
                Number("param", MapStr.EditParam, () => session.PointOf(key)!.Param, value => new SetPointCommand(key, Param: value));
                break;
            case MapObjectKind.Region when session.RegionOf(key) is { } region:
                Original(key);
                if (region.Type == ZoneGeometry.RegionTypePortal) Number("destination", MapStr.EditDestination, () => session.RegionOf(key)!.Param, value => new SetRegionCommand(key, Destination: value), !EditState.IsAdded(key) ? false : true);
                else Number("param", MapStr.EditParam, () => session.RegionOf(key)!.Param, value => new SetRegionCommand(key, Param: value), EditState.IsAdded(key));
                RegionBounds(key, session);
                break;
            case MapObjectKind.Spawn when session.RegionOf(key) is { } spawnRegion:
                Original(key);
                var added = EditState.IsAdded(key);
                Number("monster", MapStr.EditMonster, () => session.SpawnOf(session.RegionOf(key)!)?.MonsterId ?? 0, value => new SetSpawnCommand(key, MonsterId: value), added);
                Number("average", MapStr.EditAverage, () => session.SpawnOf(session.RegionOf(key)!)?.Average ?? 0, value => new SetSpawnCommand(key, Average: value), added);
                Number("maximum", MapStr.EditMaximum, () => session.SpawnOf(session.RegionOf(key)!)?.Maximum ?? 0, value => new SetSpawnCommand(key, Maximum: value), added);
                Text("ratio", MapStr.EditRatio, () => (session.SpawnOf(session.RegionOf(key)!)?.Ratio ?? 0).ToString("0.##", CultureInfo.InvariantCulture), text => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ratio) ? new SetSpawnCommand(key, Ratio: ratio) : null, added);
                Text("timetable", MapStr.EditTimeTable, () => session.SpawnOf(session.RegionOf(key)!)?.TimeTable ?? string.Empty, text => new SetSpawnCommand(key, TimeTable: text), added);
                _ = spawnRegion;
                break;
        }
    }

    private void Original(string key)
    {
        if (EditState.IsAdded(key)) return;
        _editors.Children.Add(GmKit.Hint(Loc.T(MapStr.EditOriginalNote)));
    }

    private void RegionBounds(string key, MapEditSession session)
    {
        var added = EditState.IsAdded(key);
        Number("left", MapStr.EditLeft, () => session.RegionOf(key)!.X1, value => new SetRegionCommand(key, X1: value), added);
        Number("top", MapStr.EditTop, () => session.RegionOf(key)!.Y1, value => new SetRegionCommand(key, Y1: value), added);
        Number("right", MapStr.EditRight, () => session.RegionOf(key)!.X2, value => new SetRegionCommand(key, X2: value), added);
        Number("bottom", MapStr.EditBottom, () => session.RegionOf(key)!.Y2, value => new SetRegionCommand(key, Y2: value), added);
    }

    private void Number(string name, MapStr label, Func<int> read, Func<int, IEditCommand> command, bool enabled = true) =>
        Text(name, label, () => read().ToString(CultureInfo.InvariantCulture), text => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? command(value) : null, enabled);

    private void Text(string name, MapStr label, Func<string> read, Func<string, IEditCommand?> command, bool enabled = true)
    {
        var box = new TextBox { Text = read(), FontSize = Tokens.FontSizeCaption, MinHeight = 0, Padding = new Thickness(6, 2), IsEnabled = enabled };
        void Apply()
        {
            if (box.Text == read()) return;
            var built = command(box.Text ?? string.Empty);
            if (built is null)
            {
                _feedback.Text = Loc.T(MapStr.RefuseBadNumber);
                box.Text = read();
                return;
            }

            var result = _model.Edit(built);
            _feedback.Text = result.Refusal?.Text ?? string.Empty;
            if (!result.Accepted) box.Text = read();
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Apply();
            e.Handled = true;
        };
        box.LostFocus += (_, _) => Apply();
        _syncs.Add(() =>
        {
            if (!box.IsFocused) box.Text = read();
        });
        AddLine(Loc.T(label), box);
        _fields[name] = box;
    }

    private void Toggle(string name, MapStr label, Func<bool> read, Func<bool, IEditCommand> command)
    {
        var box = new CheckBox { Content = Loc.T(label), IsChecked = read(), FontSize = Tokens.FontSizeCaption, MinHeight = 0 };
        var syncing = false;
        box.IsCheckedChanged += (_, _) =>
        {
            if (syncing) return;
            var result = _model.Edit(command(box.IsChecked == true));
            _feedback.Text = result.Refusal?.Text ?? string.Empty;
            if (!result.Accepted)
            {
                syncing = true;
                box.IsChecked = read();
                syncing = false;
            }
        };
        _syncs.Add(() =>
        {
            syncing = true;
            box.IsChecked = read();
            syncing = false;
        });
        _editors.Children.Add(box);
        _fields[name] = box;
    }

    private void AddLine(string label, Control editor)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("132,*") };
        line.Children.Add(new TextBlock { Text = label, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(editor, 1);
        line.Children.Add(editor);
        _editors.Children.Add(line);
    }
}
