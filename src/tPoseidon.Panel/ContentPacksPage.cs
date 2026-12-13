using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed class ContentPacksPage : StackPanel
{
    private readonly ContentPacksModel _model;
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
    private readonly ListBox _packs = new() { MinHeight = 70, MaxHeight = 180 };
    private readonly Button _new = GmKit.Plain(Loc.T(Str.ContentPageNewPack), primary: true);
    private readonly Button _edit = GmKit.Plain(Loc.T(Str.ContentPageEdit));
    private readonly Button _switch = GmKit.Plain(Loc.T(Str.ContentPageSwitchOff));
    private readonly Button _remove = GmKit.Plain(Loc.T(Str.ContentPageRemove));
    private readonly Button _checkAll = GmKit.Plain(Loc.T(Str.ContentPageCheckAll));
    private readonly Button _apply = GmKit.Plain(Loc.T(Str.ContentPageApplyToTestServer));
    private readonly Button _publish = GmKit.Plain(Loc.T(Str.ContentPagePublish));
    private readonly TextBlock _packNote = GmKit.Hint(string.Empty);
    private readonly Border _packSection;
    private readonly TextBox _id = GmKit.Box(string.Empty, 200);
    private readonly TextBox _name = GmKit.Box(string.Empty, 240);
    private readonly TextBox _version = GmKit.Box(string.Empty, 70, "1");
    private readonly TextBox _author = GmKit.Box(string.Empty, 200);
    private readonly TextBox _description = GmKit.Box(string.Empty, 460);
    private readonly Button _save = GmKit.Plain(Loc.T(Str.ContentPageSave), primary: true);
    private readonly Button _close = GmKit.Plain(Loc.T(Str.ContentPageClose));
    private readonly TextBlock _idProblem = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly Border _draftSection;
    private readonly StackPanel _claimList = new() { Spacing = 2 };
    private readonly TextBox _claimTable = GmKit.Box(string.Empty, 240);
    private readonly TextBox _claimCount = GmKit.Box(string.Empty, 80, "10");
    private readonly Button _claimFind = GmKit.Plain(Loc.T(Str.ContentPageFindFreeIds));
    private readonly Button _claimAdd = GmKit.Plain(Loc.T(Str.ContentPageAddTheRange));
    private readonly TextBlock _claimOffer = new() { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
    private readonly Border _claimSection;
    private readonly ListBox _tables = new() { MinHeight = 50, MaxHeight = 140 };
    private readonly TextBox _tableName = GmKit.Box(string.Empty, 240);
    private readonly TextBox _tableLike = GmKit.Box(string.Empty, 240);
    private readonly Button _tableAdd = GmKit.Plain(Loc.T(Str.ContentPageAddTheTable));
    private readonly Button _tableRemove = GmKit.Plain(Loc.T(Str.ContentPageRemoveTheTable));
    private readonly TextBlock _tableNote = GmKit.Hint(string.Empty);
    private readonly Border _tableSection;
    private readonly ListBox _rows = new() { MinHeight = 60, MaxHeight = 200 };
    private readonly Button _rowAdd = GmKit.Plain(Loc.T(Str.ContentPageAddARow));
    private readonly Button _rowRemove = GmKit.Plain(Loc.T(Str.ContentPageRemoveTheRow));
    private readonly StackPanel _cells = new() { Spacing = 3 };
    private readonly ComboBox _columnPicker = new() { Height = 22, MinHeight = 0, MinWidth = 260, FontSize = Tokens.FontSizeBody };
    private readonly Button _columnAdd = GmKit.Plain(Loc.T(Str.ContentPageAddTheColumn));
    private readonly TextBox _template = GmKit.Box(string.Empty, 240);
    private readonly Button _templateUse = GmKit.Plain(Loc.T(Str.ContentPageCopyValuesFrom));
    private readonly TextBlock _rowHelp = GmKit.Hint(string.Empty);
    private readonly Border _rowSection;
    private readonly TextBlock _checkSummary = new() { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _issues = new() { MinHeight = 40, MaxHeight = 220 };
    private readonly Border _checkSection;
    private bool _filling;
    private bool _selectLastRow;
    private IReadOnlyList<ContentColumn> _columns = [];

    public ContentPacksPage(ContentPacksModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
        _packSection = GmKit.Section(Loc.T(Str.ContentPagePacks), Loc.T(Str.ContentPageAPackIsOneFileOf), _packs, GmKit.Line(_new, _edit, _switch, _remove, _checkAll, _apply, _publish), _packNote, _status);
        Children.Add(_packSection);
        _draftSection = GmKit.Section(
            Loc.T(Str.ContentPageThePack),
            Loc.T(Str.ContentPageTheIdIsTheFileName),
            GmKit.Line(GmKit.Field(Loc.T(Str.ContentPageId), _id), GmKit.Field(Loc.T(Str.ContentPageName), _name), GmKit.Field(Loc.T(Str.ContentPageVersion), _version), GmKit.Field(Loc.T(Str.ContentPageAuthor), _author)),
            GmKit.Field(Loc.T(Str.ContentPageDescription), _description),
            _idProblem,
            GmKit.Line(_save, _close));
        Children.Add(_draftSection);
        _claimSection = GmKit.Section(
            Loc.T(Str.ContentPageIdRanges),
            Loc.T(Str.ContentPageARowOfAnExistingTable),
            _claimList,
            GmKit.Line(GmKit.Field(Loc.T(Str.ContentPageTable), _claimTable), GmKit.Field(Loc.T(Str.ContentPageHowManyIds), _claimCount), _claimFind, _claimAdd),
            _claimOffer);
        Children.Add(_claimSection);
        _tableSection = GmKit.Section(
            Loc.T(Str.ContentPageTables),
            Loc.T(Str.ContentPageATableThatTheGameData),
            _tables,
            GmKit.Line(GmKit.Field(Loc.T(Str.ContentPageTableName), _tableName), GmKit.Field(Loc.T(Str.ContentPageCopyTheColumnsOfTable), _tableLike), _tableAdd, _tableRemove),
            _tableNote);
        Children.Add(_tableSection);
        _rowSection = GmKit.Section(
            Loc.T(Str.ContentPageRows),
            Loc.T(Str.ContentPageOneLinePerRowSelectARow),
            _rows,
            GmKit.Line(_rowAdd, _rowRemove),
            _cells,
            GmKit.Line(GmKit.Field(Loc.T(Str.ContentPageColumn), _columnPicker), _columnAdd, GmKit.Field(Loc.T(Str.ContentPageTemplateRowTableKey), _template), _templateUse),
            _rowHelp);
        Children.Add(_rowSection);
        _checkSection = GmKit.Section(Loc.T(Str.ContentPageCheck), Loc.T(Str.ContentPageTheCheckRunsAfterEveryChange), _checkSummary, _issues);
        Children.Add(_checkSection);
        Wire();
        _model.Changed += () => Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    public ContentPacksModel Model => _model;

    public ListBox PackList => _packs;

    public Button NewButton => _new;

    public Button EditButton => _edit;

    public Button SwitchButton => _switch;

    public Button RemoveButton => _remove;

    public Button CheckAllButton => _checkAll;

    public Button ApplyButton => _apply;

    public Button PublishButton => _publish;

    public TextBox IdBox => _id;

    public TextBox NameBox => _name;

    public TextBox VersionBox => _version;

    public TextBox AuthorBox => _author;

    public TextBox DescriptionBox => _description;

    public Button SaveButton => _save;

    public Button CloseButton => _close;

    public TextBox ClaimTableBox => _claimTable;

    public TextBox ClaimCountBox => _claimCount;

    public Button ClaimFindButton => _claimFind;

    public Button ClaimAddButton => _claimAdd;

    public TextBox TableNameBox => _tableName;

    public TextBox TableLikeBox => _tableLike;

    public Button TableAddButton => _tableAdd;

    public Button TableRemoveButton => _tableRemove;

    public ListBox TableList => _tables;

    public ListBox RowList => _rows;

    public Button RowAddButton => _rowAdd;

    public Button RowRemoveButton => _rowRemove;

    public ComboBox ColumnPicker => _columnPicker;

    public Button ColumnAddButton => _columnAdd;

    public TextBox TemplateBox => _template;

    public Button TemplateUseButton => _templateUse;

    public ListBox IssueList => _issues;

    public string StatusText => _status.Text ?? string.Empty;

    public string ClaimOfferText => _claimOffer.Text ?? string.Empty;

    public string IdProblemText => _idProblem.Text ?? string.Empty;

    public string CheckSummaryText => _checkSummary.Text ?? string.Empty;

    public string TableNoteText => _tableNote.Text ?? string.Empty;

    public IReadOnlyList<(string Column, TextBox Box)> CellBoxes => _cells.Children.OfType<Grid>().Select(grid => (((TextBlock)grid.Children[0]).Tag as string ?? string.Empty, (TextBox)grid.Children[1])).ToList();

    public IReadOnlyList<string> ClaimLines => _claimList.Children.OfType<StackPanel>().Select(line => ((TextBlock)line.Children[0]).Text ?? string.Empty).ToList();

    public bool DraftVisible => _draftSection.IsVisible;

    public bool RowsVisible => _rowSection.IsVisible;

    public IReadOnlyList<Button> ClaimRemoveButtons => _claimList.Children.OfType<StackPanel>().Select(line => (Button)line.Children[1]).ToList();

    private void Wire()
    {
        _packs.SelectionChanged += (_, _) => RefreshButtons();
        _new.Click += (_, _) => OnNew();
        _edit.Click += (_, _) =>
        {
            if (SelectedPack is { } pack) _model.Open(pack.Id);
        };
        _switch.Click += async (_, _) =>
        {
            if (SelectedPack is { } pack) await _model.SwitchAsync(pack.Id, !pack.Enabled).ConfigureAwait(true);
        };
        _remove.Click += async (_, _) =>
        {
            if (SelectedPack is { } pack) await _model.RemoveAsync(pack.Id).ConfigureAwait(true);
        };
        _checkAll.Click += async (_, _) => await _model.CheckFolderAsync().ConfigureAwait(true);
        _apply.Click += async (_, _) => await _model.ApplyAsync(CancellationToken.None).ConfigureAwait(true);
        _publish.Click += async (_, _) => await _model.PublishAsync().ConfigureAwait(true);
        _id.TextChanged += (_, _) => OnIdChanged();
        _name.LostFocus += (_, _) => CommitHeader();
        _version.LostFocus += (_, _) => CommitHeader();
        _author.LostFocus += (_, _) => CommitHeader();
        _description.LostFocus += (_, _) => CommitHeader();
        _save.Click += async (_, _) =>
        {
            CommitHeader();
            if (_model.Draft is not null) await _model.SaveAsync().ConfigureAwait(true);
        };
        _close.Click += (_, _) => _model.CloseDraft();
        _claimFind.Click += (_, _) => FindClaim();
        _claimAdd.Click += (_, _) => AddClaim();
        _tables.SelectionChanged += (_, _) =>
        {
            if (_filling) return;
            if (_tables.SelectedItem is ListBoxItem { Tag: string name }) _model.SelectTable(name);
        };
        _tableAdd.Click += (_, _) => AddTable();
        _tableRemove.Click += (_, _) =>
        {
            if (_model.SelectedTable is { } table && _model.Draft is not null) _model.RemoveTable(table);
        };
        _tableName.TextChanged += (_, _) => RefreshTableNote();
        _rows.SelectionChanged += (_, _) =>
        {
            if (!_filling) RefreshCells();
        };
        _rowAdd.Click += (_, _) =>
        {
            if (_model.SelectedTable is not { } table || _model.Draft?.Table(table) is null) return;
            _selectLastRow = true;
            _model.AddRow(table);
        };
        _rowRemove.Click += (_, _) =>
        {
            if (_model.SelectedTable is { } table && SelectedRow is { } row) _model.RemoveRow(table, row);
        };
        _columnAdd.Click += (_, _) => AddColumn();
        _templateUse.Click += (_, _) => UseTemplate();
        _issues.SelectionChanged += (_, _) => FocusIssueRow();
    }

    private ContentPackLine? SelectedPack => _packs.SelectedItem is ListBoxItem { Tag: ContentPackLine line } ? line : null;

    private DraftRow? SelectedRow => _rows.SelectedItem is ListBoxItem { Tag: DraftRow row } ? row : null;

    private void OnNew()
    {
        _model.StartNew(string.Empty, string.Empty, string.Empty, string.Empty);
        _id.IsEnabled = true;
        _id.Focus();
    }

    private void OnIdChanged()
    {
        if (_filling || _model.Draft is null || !_model.IsNewDraft) return;
        _model.Draft.Id = _id.Text ?? string.Empty;
        RefreshIdProblem();
        RefreshButtons();
    }

    private void CommitHeader()
    {
        if (_filling || _model.Draft is not { } draft) return;
        var version = int.TryParse(_version.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed >= 1 ? parsed : draft.Version;
        if (_model.IsNewDraft) draft.Id = _id.Text ?? string.Empty;
        _model.SetHeader(_name.Text ?? string.Empty, version, _author.Text ?? string.Empty, _description.Text ?? string.Empty);
    }

    private void FindClaim()
    {
        if (!TryClaim(out var table, out var count)) return;
        var offer = _model.Offer(table, count);
        _claimOffer.Text = offer.Range is { } range
            ? Loc.F(Str.ContentPageFreeBlockFound, range.From, range.To, offer.FreeBlocks)
            : offer.Problem;
    }

    private void AddClaim()
    {
        if (!TryClaim(out var table, out var count)) return;
        var offer = _model.AddClaim(table, count);
        _claimOffer.Text = offer.Range is { } range ? Loc.F(Str.ContentPageRangeAdded, table, range.From, range.To) : offer.Problem;
    }

    private bool TryClaim(out string table, out long count)
    {
        table = (_claimTable.Text ?? string.Empty).Trim();
        count = 0;
        if (_model.Draft is null) return false;
        if (!_model.BaseReady)
        {
            _claimOffer.Text = Loc.T(Str.ContentPageTheGameDataIsStillLoading);
            return false;
        }

        if (!long.TryParse(_claimCount.Text, NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1)
        {
            _claimOffer.Text = Loc.T(Str.ContentPageTypeAHowManyNumberFrom1);
            return false;
        }

        return true;
    }

    private void AddTable()
    {
        if (_model.Draft is null || !_model.BaseReady) return;
        var name = (_tableName.Text ?? string.Empty).Trim();
        if (!PackDraft.IsValidName(name))
        {
            _tableNote.Text = Loc.T(Str.ContentPageATableNameHasOnlyLettersDigits);
            return;
        }

        _model.AddTable(name, (_tableLike.Text ?? string.Empty).Trim());
        _tableName.Text = string.Empty;
        _tableLike.Text = string.Empty;
    }

    private void RefreshTableNote()
    {
        if (_filling) return;
        var name = (_tableName.Text ?? string.Empty).Trim();
        if (name.Length == 0 || !_model.BaseReady)
        {
            _tableNote.Text = string.Empty;
            return;
        }

        _tableNote.Text = TableKindText(name);
    }

    private string TableKindText(string name)
    {
        var columns = _model.Draft is null ? [] : _model.ColumnsOf(name);
        return columns.Count > 0 ? Loc.F(Str.ContentPageTheGameDataHasThisTable, columns.Count) : Loc.T(Str.ContentPageNewTableNeedsALikeTable);
    }

    private void AddColumn()
    {
        if (_model.SelectedTable is not { } table || SelectedRow is not { } row || _columnPicker.SelectedItem is not ComboBoxItem { Tag: ContentColumn column }) return;
        var numeric = !string.Equals(column.DataType, "String", StringComparison.OrdinalIgnoreCase) && !string.Equals(column.DataType, "Time", StringComparison.OrdinalIgnoreCase);
        _model.SetCell(table, row, column.Name, column.Inherited.Length > 0 ? column.Inherited : (numeric ? "0" : string.Empty));
    }

    private void UseTemplate()
    {
        if (_model.SelectedTable is not { } table || SelectedRow is not { } row || _model.RowKey(table, row) is not { } key) return;
        _model.SetRowLike(table, key, (_template.Text ?? string.Empty).Trim());
    }

    private void FocusIssueRow()
    {
        if (_issues.SelectedItem is not ListBoxItem { Tag: ContentIssueLine issue } || issue.Table is null || _model.Draft?.Table(issue.Table) is null) return;
        if (!string.Equals(_model.SelectedTable, issue.Table, StringComparison.Ordinal)) _model.SelectTable(issue.Table);
    }

    private void Refresh()
    {
        _filling = true;
        try
        {
            _status.Text = _model.Status;
            RefreshPacks();
            RefreshDraft();
            RefreshTables();
            RefreshRows();
            RefreshCheck();
        }
        finally
        {
            _filling = false;
        }

        RefreshCells();
        RefreshButtons();
    }

    private void RefreshPacks()
    {
        var selected = SelectedPack?.Id;
        _packs.Items.Clear();
        foreach (var pack in _model.Packs)
        {
            _packs.Items.Add(new ListBoxItem { Content = PackText(pack), Tag = pack });
        }

        _packs.SelectedIndex = selected is null ? -1 : _model.Packs.ToList().FindIndex(pack => pack.Id == selected);
        _packNote.Text = _model.Packs.Count == 0 ? Loc.T(Str.ContentPageNoPacksYetPressNewPack) : (_model.BaseReady ? string.Empty : (_model.BaseFailed ? string.Empty : Loc.T(Str.ContentPageTheGameDataIsStillLoading)));
    }

    private static string PackText(ContentPackLine pack)
    {
        var state = !pack.Readable ? Loc.T(Str.ContentPageUnreadable)
            : !pack.Enabled ? Loc.T(Str.ContentPageSwitchedOff)
            : !pack.Checked ? Loc.T(Str.ContentPageNotCheckedYet)
            : pack.Accepted ? Loc.T(Str.ContentPageAccepted)
            : Loc.F(Str.ContentPageRefusedWithErrors, pack.Errors);
        return Loc.F(Str.ContentPagePackLine, pack.Id, pack.Version, pack.Name, pack.Tables, pack.Rows, state);
    }

    private void RefreshDraft()
    {
        var draft = _model.Draft;
        _draftSection.IsVisible = draft is not null;
        _claimSection.IsVisible = draft is not null;
        _tableSection.IsVisible = draft is not null;
        _checkSection.IsVisible = draft is not null;
        if (draft is null) return;
        _id.IsEnabled = _model.IsNewDraft;
        SetText(_id, draft.Id);
        SetText(_name, draft.Name);
        SetText(_version, draft.Version.ToString(CultureInfo.InvariantCulture));
        SetText(_author, draft.Author);
        SetText(_description, draft.Description);
        _save.Content = _model.IsNewDraft ? Loc.T(Str.ContentPageCreateThePack) : Loc.T(Str.ContentPageSave);
        _claimList.Children.Clear();
        foreach (var (table, ranges) in draft.Claims)
        {
            foreach (var range in ranges.OrderBy(range => range.From))
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                line.Children.Add(new TextBlock { Text = Loc.F(Str.ContentPageClaimLine, table, range.From, range.To), VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeBody });
                var remove = GmKit.Plain(Loc.T(Str.ContentPageRemove));
                var captured = (table, range);
                remove.Click += (_, _) => _model.RemoveClaim(captured.table, captured.range);
                line.Children.Add(remove);
                _claimList.Children.Add(line);
            }
        }

        RefreshIdProblem();
    }

    private void RefreshIdProblem()
    {
        var draft = _model.Draft;
        if (draft is null || !_model.IsNewDraft)
        {
            _idProblem.Text = string.Empty;
            return;
        }

        if (draft.Id.Length == 0) _idProblem.Text = Loc.T(Str.ContentPageTypeAnIdForThePack);
        else if (!PackDraft.IsValidId(draft.Id)) _idProblem.Text = ContentMessages.Text(ContentMessages.FolderIdBad, [draft.Id]);
        else if (!_model.Folder.IsFree(draft.Id)) _idProblem.Text = ContentMessages.Text(ContentMessages.FolderExists, [draft.Id]);
        else _idProblem.Text = string.Empty;
    }

    private void RefreshTables()
    {
        _tables.Items.Clear();
        var draft = _model.Draft;
        if (draft is null) return;
        foreach (var table in draft.Tables)
        {
            _tables.Items.Add(new ListBoxItem { Content = Loc.F(Str.ContentPageTableLine, table.Name, table.Rows.Count), Tag = table.Name });
        }

        var index = draft.Tables.FindIndex(table => string.Equals(table.Name, _model.SelectedTable, StringComparison.Ordinal));
        _tables.SelectedIndex = index;
    }

    private void RefreshRows()
    {
        var selected = SelectedRow;
        _rows.Items.Clear();
        var draft = _model.Draft;
        var table = _model.SelectedTable is { } name ? draft?.Table(name) : null;
        _rowSection.IsVisible = table is not null;
        if (table is null) return;
        foreach (var row in table.Rows)
        {
            _rows.Items.Add(new ListBoxItem { Content = _model.Label(table.Name, row), Tag = row });
        }

        var index = selected is null ? -1 : table.Rows.IndexOf(selected);
        if (_selectLastRow)
        {
            index = table.Rows.Count - 1;
            _selectLastRow = false;
        }

        _rows.SelectedIndex = index;
    }

    private void RefreshCells()
    {
        _cells.Children.Clear();
        _columnPicker.Items.Clear();
        _rowHelp.Text = string.Empty;
        _columns = [];
        if (_model.SelectedTable is not { } table || SelectedRow is not { } row || _model.Draft is null) return;
        _columns = _model.ColumnsOf(table, row);
        var byName = _columns.ToDictionary(column => column.Name, column => column, StringComparer.Ordinal);
        foreach (var (column, value) in row.Cells)
        {
            byName.TryGetValue(column, out var help);
            _cells.Children.Add(CellLine(table, row, column, value, help));
        }

        foreach (var column in _columns.Where(column => !row.Has(column.Name)))
        {
            _columnPicker.Items.Add(new ComboBoxItem { Content = ColumnText(column), Tag = column });
        }

        if (_columnPicker.ItemCount > 0 && _columnPicker.SelectedIndex < 0) _columnPicker.SelectedIndex = 0;
        var key = _model.RowKey(table, row);
        SetText(_template, key is null ? string.Empty : _model.Draft.RowLikeOf(table, key) ?? string.Empty);
        _rowHelp.Text = _columns.Count == 0 ? Loc.T(Str.ContentPageNoColumnListForThisTable) : Loc.T(Str.ContentPageAColumnLeftOutTakesTheValue);
    }

    private static string ColumnText(ContentColumn column) =>
        column.IsKey ? Loc.F(Str.ContentPageColumnKeyHelp, column.Name, column.DataType) : Loc.F(Str.ContentPageColumnHelp, column.Name, column.DataType);

    private Grid CellLine(string table, DraftRow row, string column, string value, ContentColumn? help)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("260,*,Auto") };
        var label = new TextBlock { Text = help is null ? column : ColumnText(help), Tag = column, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis };
        var box = GmKit.Box(help is { Inherited.Length: > 0 } ? help.Inherited : string.Empty, double.NaN, value);
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.LostFocus += (_, _) => Commit(table, row, column, box);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit(table, row, column, box);
        };
        var remove = GmKit.Plain(Loc.T(Str.ContentPageRemove));
        remove.Margin = new Thickness(6, 0, 0, 0);
        remove.IsEnabled = help is not { IsKey: true };
        remove.Click += (_, _) => _model.RemoveCell(table, row, column);
        Grid.SetColumn(box, 1);
        Grid.SetColumn(remove, 2);
        grid.Children.Add(label);
        grid.Children.Add(box);
        grid.Children.Add(remove);
        return grid;
    }

    private void Commit(string table, DraftRow row, string column, TextBox box)
    {
        if (_filling) return;
        var text = box.Text ?? string.Empty;
        if (string.Equals(row.Get(column), text, StringComparison.Ordinal)) return;
        _model.SetCell(table, row, column, text);
    }

    private void RefreshCheck()
    {
        _issues.Items.Clear();
        if (_model.Draft is null)
        {
            _checkSummary.Text = string.Empty;
            return;
        }

        foreach (var issue in _model.Issues)
        {
            _issues.Items.Add(new ListBoxItem { Content = (issue.IsError ? Loc.T(Str.ContentPageErrorMark) : Loc.T(Str.ContentPageWarningMark)) + " " + issue.Text, Tag = issue, Foreground = issue.IsError ? Tokens.Danger : Tokens.Warning });
        }

        var errors = _model.Issues.Count(issue => issue.IsError);
        var warnings = _model.Issues.Count - errors;
        _checkSummary.Text = !_model.BaseReady ? Loc.T(Str.ContentPageTheGameDataIsStillLoading)
            : _model.Checking ? Loc.T(Str.ContentPageChecking)
            : _model.DraftAccepted is null ? Loc.T(Str.ContentPageNotCheckedYet)
            : _model.DraftAccepted == true ? Loc.F(Str.ContentPageTheServerWillAcceptThisPack, warnings)
            : Loc.F(Str.ContentPageTheServerWillRefuseThisPack, errors, warnings);
        _checkSummary.Foreground = _model.DraftAccepted switch { true => Tokens.Success, false => Tokens.Danger, _ => Tokens.TextSecondary };
    }

    private void RefreshButtons()
    {
        var pack = SelectedPack;
        _edit.IsEnabled = pack is { Readable: true };
        _switch.IsEnabled = pack is { Readable: true };
        _switch.Content = pack is { Enabled: false } ? Loc.T(Str.ContentPageSwitchOn) : Loc.T(Str.ContentPageSwitchOff);
        _remove.IsEnabled = pack is not null;
        _checkAll.IsEnabled = _model.BaseReady;
        _publish.IsEnabled = true;
        var drafting = _model.Draft is not null;
        _claimFind.IsEnabled = drafting && _model.BaseReady;
        _claimAdd.IsEnabled = drafting && _model.BaseReady;
        _tableAdd.IsEnabled = drafting && _model.BaseReady;
        _tableRemove.IsEnabled = drafting && _model.SelectedTable is not null;
        _rowAdd.IsEnabled = _model.SelectedTable is not null;
        _rowRemove.IsEnabled = SelectedRow is not null;
        _columnAdd.IsEnabled = SelectedRow is not null && _columnPicker.ItemCount > 0;
        _templateUse.IsEnabled = SelectedRow is not null;
        _save.IsEnabled = drafting && (!_model.IsNewDraft || PackDraft.IsValidId(_model.Draft!.Id));
    }

    private static void SetText(TextBox box, string text)
    {
        if (!string.Equals(box.Text ?? string.Empty, text, StringComparison.Ordinal)) box.Text = text;
    }
}
