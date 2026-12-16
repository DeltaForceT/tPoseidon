using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class GrowthSectionView : StackPanel
{
    private readonly GrowthModel _model;
    private readonly PackCardsView _pack;
    private readonly ComboBox _table = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 320 };
    private readonly ComboBox _field = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 160 };
    private readonly TextBox _from = GmKit.Box(Loc.T(Str.ItemEdMinLevel), 110);
    private readonly TextBox _to = GmKit.Box(Loc.T(Str.ItemEdMaxLevel), 110);
    private readonly TextBlock _limits = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _chartNote = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly CurveChart _chart = new();
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly Banner _noChart = new();
    private readonly ListBox _list = new() { Height = 360, FontSize = Tokens.FontSizeCaption };
    private readonly StackPanel _jobGrid = new() { Spacing = 6 };
    private readonly Button _revertRange = PageParts.Action(Loc.T(Str.GrowthEdRevertRange));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly ComboBox _bulkMode = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 220 };
    private readonly TextBox _bulkAmount = GmKit.Box(Loc.T(Str.MonsterEdBulkAmount), 120);
    private readonly Button _bulkApply = PageParts.Action(Loc.T(Str.GrowthEdBulkApply), primary: true);
    private readonly TextBlock _bulkInfo = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<(int Id, string Field), (TextBox Box, TextBlock Original, Button Reset)> _jobBoxes = [];
    private IReadOnlyList<string> _tableLabels = [];
    private IReadOnlyList<string> _fieldChoices = [];
    private string _jobBuilt = string.Empty;
    private bool _syncing;

    public GrowthSectionView(GrowthModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<GrowthRow>((row, _) => Row(row));
        _table.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _table.SelectedIndex >= 0 && _table.SelectedIndex < _model.Tables.Count)
            {
                _model.SelectTable(_model.Tables[_table.SelectedIndex].Table);
            }
        };
        _field.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _field.SelectedItem is string field)
            {
                _model.SelectField(field);
            }
        };
        _from.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.SetRange(RowViewKit.ParseNumber(_from.Text), RowViewKit.ParseNumber(_to.Text));
            }
        };
        _to.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.SetRange(RowViewKit.ParseNumber(_from.Text), RowViewKit.ParseNumber(_to.Text));
            }
        };
        _revertRange.Click += (_, _) => _model.RevertRange();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _bulkMode.ItemsSource = new[] { BulkMode.Percent, BulkMode.Add, BulkMode.Set }.Select(BulkLabels.Mode).ToList();
        _bulkMode.SelectedIndex = 0;
        _bulkApply.Click += (_, _) =>
        {
            if (_bulkMode.SelectedIndex >= 0)
            {
                _model.Bulk((BulkMode)_bulkMode.SelectedIndex, _bulkAmount.Text ?? string.Empty);
            }
        };
        var chooser = RowViewKit.Row(_table, _field, _from, _to);
        var bulk = RowViewKit.Row(_bulkMode, _bulkAmount, _bulkApply, _revertRange);
        var edits = RowViewKit.Row(_undo, _redo, _revertAll);
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataGrowth), Loc.T(Str.GrowthEdIntro), chooser, _limits));
        Children.Add(_issues);
        Children.Add(PageParts.Card(Loc.T(Str.GrowthEdChartCard), Loc.T(Str.GrowthEdChartNote), _chart, _chartNote, _noChart));
        Children.Add(PageParts.Card(Loc.T(Str.GrowthEdRowsCard), Loc.T(Str.GrowthEdRowsNote), _list, _jobGrid));
        Children.Add(PageParts.Card(Loc.T(Str.GrowthEdBulkCard), Loc.T(Str.GrowthEdBulkNote), bulk, _bulkInfo));
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += () => RowViewKit.OnUi(Sync);
        Sync();
    }

    public PackCardsView Pack => _pack;

    public ComboBox TableChoice => _table;

    public ComboBox FieldChoice => _field;

    public TextBox From => _from;

    public TextBox To => _to;

    public ListBox List => _list;

    public CurveChart Chart => _chart;

    public TextBlock Limits => _limits;

    public TextBlock ChartNote => _chartNote;

    public Banner NoteBanner => _note;

    public Banner IssuesBanner => _issues;

    public Button RevertRangeButton => _revertRange;

    public Button BulkApplyButton => _bulkApply;

    public ComboBox BulkModeChoice => _bulkMode;

    public TextBox BulkAmount => _bulkAmount;

    public TextBlock BulkInfo => _bulkInfo;

    public TextBlock DiffLine => _diff;

    public StackPanel JobGrid => _jobGrid;

    public IReadOnlyDictionary<(int Id, string Field), TextBox> JobBoxes => _jobBoxes.ToDictionary(pair => pair.Key, pair => pair.Value.Box);

    private Grid Row(GrowthRow? row)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,160,200,Auto") };
        if (row is null)
        {
            return grid;
        }

        var label = new TextBlock { Text = GrowthModel.KeyLabel(_model.Table, row.Id), VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
        var original = new TextBlock { Text = row.Changed ? row.Original : string.Empty, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
        var box = RowViewKit.FieldBox(180);
        box.Text = row.Value;
        box.Foreground = row.Changed ? Tokens.Accent : Tokens.TextPrimary;
        var id = row.Id;
        RowViewKit.Wire(box, text =>
        {
            if (!_syncing && !string.Equals(text, _model.Value(id, _model.Field), StringComparison.Ordinal) && !_model.Edit(id, text))
            {
                box.Text = _model.Value(id, _model.Field);
            }
        });
        var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
        reset.IsVisible = row.Changed;
        reset.Click += (_, _) => _model.RevertCell(id, _model.Field);
        RowViewKit.Place(grid, label, 0, 0);
        RowViewKit.Place(grid, original, 1, 0);
        RowViewKit.Place(grid, box, 2, 0);
        RowViewKit.Place(grid, reset, 3, 0);
        return grid;
    }

    private void Sync()
    {
        _syncing = true;
        var tables = _model.Tables.Select(kind => GrowthModel.TableLabel(kind.Table)).ToList();
        if (!tables.SequenceEqual(_tableLabels))
        {
            _tableLabels = tables;
            _table.ItemsSource = tables;
        }

        _table.SelectedIndex = _model.Tables.ToList().FindIndex(kind => string.Equals(kind.Table, _model.Table, StringComparison.Ordinal));
        var fields = _model.FieldChoices;
        if (!fields.SequenceEqual(_fieldChoices))
        {
            _fieldChoices = fields;
            _field.ItemsSource = fields.ToList();
        }

        _field.SelectedItem = _model.Field;
        _field.IsVisible = fields.Count > 1 && !_model.IsJob;
        _from.Text = _model.From?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _to.Text = _model.To?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _from.IsVisible = !_model.IsJob;
        _to.IsVisible = !_model.IsJob;
        _list.IsVisible = !_model.IsJob;
        _jobGrid.IsVisible = _model.IsJob;
        _chart.IsVisible = !_model.IsJob;
        _list.ItemsSource = _model.Rows;
        _syncing = false;
        _limits.Text = _model.Session is null ? string.Empty : _model.LimitText;
        _chart.Curve = _model.Curve;
        _chartNote.Text = _model.Curve is null || _model.Curve.Ids.Count < 2 ? string.Empty : Loc.F(Str.GrowthEdChartLegend, GrowthModel.Number(_chart.Highest), _model.Curve.Ids[0], _model.Curve.Ids[^1]);
        PackCardsView.Show(_noChart, BannerKind.Info, _model.Session is not null && _model.Tables.All(kind => kind.Table != GrowthCharts.LevelExpTable) ? Loc.T(Str.GrowthEdNoChartFiles) : string.Empty);
        BuildJob();
        RefreshJob();
        _revertRange.IsEnabled = _model.CanRevertRange || _model.IsJob && _model.Session?.ChangeCount > 0;
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _bulkApply.IsEnabled = !_model.Flow.Busy && _model.Rows.Count > 0 && !_model.IsJob;
        _bulkInfo.Text = (_model.IsJob ? Loc.T(Str.GrowthEdBulkJob) : Loc.F(Str.GrowthEdBulkScope, _model.Rows.Count)) + (_model.BulkText.Length > 0 ? "  " + _model.BulkText : string.Empty);
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_note, BannerKind.Warning, _model.NoteText);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
    }

    private void BuildJob()
    {
        var signature = _model.IsJob ? _model.Session?.GetHashCode().ToString(CultureInfo.InvariantCulture) ?? string.Empty : string.Empty;
        if (signature == _jobBuilt)
        {
            return;
        }

        _jobBuilt = signature;
        _jobBoxes.Clear();
        _jobGrid.Children.Clear();
        if (!_model.IsJob || _model.Session is null)
        {
            return;
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*,*,*,*") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var group = 0; group < JobGrowthWeights.GroupFields.Count; group++)
        {
            RowViewKit.Place(grid, new TextBlock { Text = Loc.F(Str.GrowthEdGroup, group + 1), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, group + 1, 0);
        }

        var line = 1;
        foreach (var id in _model.Session.Ids(GrowthCharts.JobTable).Order())
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            RowViewKit.Place(grid, new TextBlock { Text = GrowthModel.KeyLabel(GrowthCharts.JobTable, id), VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, line);
            for (var group = 0; group < JobGrowthWeights.GroupFields.Count; group++)
            {
                var field = JobGrowthWeights.GroupFields[group];
                var cell = id;
                var cellField = field;
                var stack = new StackPanel { Spacing = 2 };
                var box = RowViewKit.FieldBox(80);
                RowViewKit.Wire(box, text =>
                {
                    if (!_syncing && !string.Equals(text, _model.Value(cell, cellField), StringComparison.Ordinal))
                    {
                        _model.Edit(cell, cellField, text);
                    }
                });
                var original = new TextBlock { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
                var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
                reset.Click += (_, _) => _model.RevertCell(cell, cellField);
                stack.Children.Add(box);
                stack.Children.Add(RowViewKit.Row(original, reset));
                RowViewKit.Place(grid, stack, group + 1, line);
                _jobBoxes[(id, field)] = (box, original, reset);
            }

            line++;
        }

        _jobGrid.Children.Add(grid);
    }

    private void RefreshJob()
    {
        if (!_model.IsJob)
        {
            return;
        }

        var was = _syncing;
        _syncing = true;
        foreach (var ((id, field), view) in _jobBoxes)
        {
            RowViewKit.SetText(view.Box, _model.Value(id, field));
            var changed = _model.IsChanged(id, field);
            view.Box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            view.Original.Text = changed ? Loc.F(Str.GrowthEdWas, _model.Original(id, field)) : string.Empty;
            view.Reset.IsVisible = changed;
        }

        _syncing = was;
    }
}
