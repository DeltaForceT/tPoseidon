using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Quests;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed class QuestEditorPanel : Border
{
    private readonly QuestEditor _editor;
    private readonly NpcEditorHub _hub;
    private readonly StackPanel _form = new() { Spacing = 8 };
    private readonly TextBlock _issues = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Danger, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _feedback = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _locked = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap };
    private readonly Button _save = GmKit.Plain(Loc.T(MapStr.QuestSave), primary: true);
    private readonly Button _delete = GmKit.Plain(Loc.T(MapStr.QuestDelete));
    private readonly Button _close = GmKit.Plain(Loc.T(MapStr.QuestClose));
    private readonly FlowChartView _chart = new() { MinHeight = 200 };
    private readonly List<TextBox> _texts = [];
    private readonly List<CatalogPicker> _pickers = [];
    private readonly List<Expander> _steps = [];
    private QuestPlaytestView _play;
    private TextBox? _idBox;

    public QuestEditorPanel(QuestEditor editor, NpcEditorHub hub)
    {
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        Background = Tokens.Surface1;
        Padding = new Thickness(10, 8);
        _play = new QuestPlaytestView(() => _editor.Playtest(), () => _editor.Draft, id => id is > 0 and <= int.MaxValue ? _hub.ItemName(id) : null);
        _save.Click += (_, _) => Save();
        _delete.Click += (_, _) => Delete();
        _close.Click += (_, _) => CloseRequested?.Invoke();
        ToolTip.SetTip(_save, Loc.T(MapStr.QuestSaveTip));
        _editor.Changed += OnChanged;
        _chart.SetGraph(Chart(), Loc.T(MapStr.FlowEmptyChart));
        BuildForm();
        var left = new ScrollViewer { Content = _form, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 10, 0) };
        var right = new StackPanel { Spacing = 8, Margin = new Thickness(10, 0, 0, 0) };
        right.Children.Add(_play);
        right.Children.Add(new TextBlock { Text = Loc.T(MapStr.FlowChartHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        right.Children.Add(new Border { Child = _chart, Height = 260, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), ClipToBounds = true });
        var rightScroll = new ScrollViewer { Content = right, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*"), RowDefinitions = new RowDefinitions("*,Auto") };
        columns.Children.Add(left);
        Grid.SetColumn(rightScroll, 1);
        columns.Children.Add(rightScroll);
        var footer = new StackPanel { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        footer.Children.Add(_issues);
        footer.Children.Add(_locked);
        footer.Children.Add(GmKit.Line(_save, _delete, _close));
        footer.Children.Add(_feedback);
        Grid.SetRow(footer, 1);
        Grid.SetColumnSpan(footer, 2);
        columns.Children.Add(footer);
        Child = columns;
        Sync();
    }

    public event Action? CloseRequested;

    public event Action<string>? DeletedQuest;

    public QuestEditor Editor => _editor;

    public void Rebuild() => BuildForm();

    public QuestPlaytestView Playtest => _play;

    public FlowChartView ChartView => _chart;

    public Button SaveButton => _save;

    public Button DeleteButton => _delete;

    public Button CloseButton => _close;

    public IReadOnlyList<TextBox> TextBoxes => _texts;

    public IReadOnlyList<CatalogPicker> Pickers => _pickers;

    public IReadOnlyList<Expander> StepExpanders => _steps;

    public TextBox? IdBox => _idBox;

    public string IssuesText => _issues.Text ?? string.Empty;

    public string FeedbackText => _feedback.Text ?? string.Empty;

    public string LockedText => _locked.Text ?? string.Empty;

    private FlowGraph Chart() => FlowGraph.ForNpc(_editor.Draft.Title.Length > 0 ? _editor.Draft.Title : _editor.Draft.Id, [new QuestBlock(_editor.Draft.Id)], id => string.Equals(id, _editor.Draft.Id, StringComparison.Ordinal) ? _editor.Draft : _hub.Quests?.Find(id)?.Quest, id => id is > 0 and <= int.MaxValue ? _hub.ItemName(id) : null);

    private void OnChanged()
    {
        _play.Restart();
        _chart.SetGraph(Chart(), Loc.T(MapStr.FlowEmptyChart));
        Sync();
    }

    private void Sync()
    {
        var draft = _editor.Draft;
        _issues.Text = _editor.Issues.Count == 0 ? string.Empty : Loc.T(MapStr.QuestIssuesHeading) + "\n" + string.Join("\n", _editor.Issues.Select(issue => "- " + issue.Message));
        _locked.Text = _editor.HandEdited ? Loc.T(MapStr.QuestHandEdited) : string.Empty;
        _save.IsEnabled = _editor.CanSave;
        _delete.IsEnabled = !_editor.IsNew && _hub.Quests?.Find(draft.Id) is not null;
        _form.IsEnabled = !_editor.HandEdited;
    }

    private void Save()
    {
        var outcome = _editor.Save();
        if (outcome.Error is not null) _feedback.Text = Loc.F(MapStr.QuestSaveFailed, outcome.Error);
        else if (outcome.Path is null) _feedback.Text = outcome.Issues.Count > 0 ? Loc.T(MapStr.QuestSaveBlocked) : string.Empty;
        else _feedback.Text = Loc.F(MapStr.QuestSaved, Path.GetFileName(outcome.Path));
        Sync();
    }

    private void Delete()
    {
        var id = _editor.Draft.Id;
        var outcome = _editor.Delete();
        if (outcome.Error is not null)
        {
            _feedback.Text = Loc.F(MapStr.QuestSaveFailed, outcome.Error);
            return;
        }

        _feedback.Text = Loc.T(MapStr.QuestDeleted);
        DeletedQuest?.Invoke(id);
    }

    private void Edit(Func<QuestDefinition, QuestDefinition> change) => _editor.Update(change);

    private void EditStep(int index, Func<QuestStep, QuestStep> change) =>
        Edit(draft => draft with { Steps = draft.Steps.Select((step, n) => n == index ? change(step) : step).ToList() });

    private void Restructure(Func<QuestDefinition, QuestDefinition> change)
    {
        Edit(change);
        BuildForm();
    }

    private StackPanel TextField(MapStr label, string value, Action<string> set, double height = 0, bool enabled = true)
    {
        var box = height > 0 ? GmKit.Lines(string.Empty, height) : GmKit.Box(string.Empty, double.NaN, value);
        if (height > 0) box.Text = value;
        box.IsEnabled = enabled;
        box.TextChanged += (_, _) => set(box.Text ?? string.Empty);
        _texts.Add(box);
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(new TextBlock { Text = Loc.T(label), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary });
        stack.Children.Add(box);
        return stack;
    }

    private static TextBox NumberBox(long value, Action<long> set, double width = 78)
    {
        var box = GmKit.Box(string.Empty, width, value.ToString(CultureInfo.InvariantCulture));
        box.TextChanged += (_, _) =>
        {
            var valid = long.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed);
            box.BorderBrush = valid ? null : Tokens.Danger;
            if (valid) set(parsed);
        };
        return box;
    }

    private static StackPanel Labelled(MapStr label, Control control)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 8, 0) };
        line.Children.Add(new TextBlock { Text = Loc.T(label), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(control);
        return line;
    }

    private static TextBlock Heading(MapStr text) => new() { Text = Loc.T(text), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(0, 6, 0, 0) };

    private static Button Tool(string glyph, MapStr tip, Action click)
    {
        var button = new Button { Content = glyph, Padding = new Thickness(5, 0), MinHeight = 0, MinWidth = 0, Height = 20, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
        button.Classes.Add("flat");
        ToolTip.SetTip(button, Loc.T(tip));
        button.Click += (_, _) => click();
        return button;
    }

    private void BuildForm()
    {
        _form.Children.Clear();
        _texts.Clear();
        _pickers.Clear();
        _steps.Clear();
        var draft = _editor.Draft;
        _form.Children.Add(new TextBlock { Text = Loc.T(MapStr.QuestEditorHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        _idBox = GmKit.Box(string.Empty, 160, draft.Id);
        _idBox.IsEnabled = _editor.IsNew;
        _idBox.TextChanged += (_, _) => Edit(d => d with { Id = _idBox.Text ?? string.Empty });
        _form.Children.Add(Labelled(MapStr.QuestFieldId, _idBox));
        _form.Children.Add(TextField(MapStr.QuestFieldTitle, draft.Title, value => Edit(d => d with { Title = value })));
        _form.Children.Add(TextField(MapStr.QuestFieldOffer, draft.OfferText, value => Edit(d => d with { OfferText = value }), 54));
        _form.Children.Add(GmKit.Line(Field(MapStr.QuestFieldAccept, draft.AcceptLabel, value => Edit(d => d with { AcceptLabel = value })), Field(MapStr.QuestFieldDecline, draft.DeclineLabel, value => Edit(d => d with { DeclineLabel = value }))));
        _form.Children.Add(Heading(MapStr.QuestRequirementsHeading));
        _form.Children.Add(Labelled(MapStr.QuestFieldMinLevel, NumberBox(draft.MinLevel, value => Edit(d => d with { MinLevel = value }), 60)));
        BuildPrerequisites(draft);
        _form.Children.Add(TextField(MapStr.QuestFieldRequirement, draft.RequirementText, value => Edit(d => d with { RequirementText = value }), 40));
        _form.Children.Add(Heading(MapStr.QuestStepsHeading));
        for (var i = 0; i < draft.Steps.Count; i++) _form.Children.Add(BuildStep(i, draft.Steps[i]));
        var addStep = GmKit.Plain(Loc.T(MapStr.QuestAddStep));
        addStep.HorizontalAlignment = HorizontalAlignment.Left;
        addStep.Click += (_, _) => Restructure(d => d with { Steps = d.Steps.Append(QuestStep.Blank()).ToList() });
        _form.Children.Add(addStep);
        _form.Children.Add(Heading(MapStr.QuestRewardsHeading));
        BuildRewards(draft);
        _form.Children.Add(TextField(MapStr.QuestFieldThanks, draft.ThanksText, value => Edit(d => d with { ThanksText = value }), 40));
        _form.Children.Add(TextField(MapStr.QuestFieldBagFull, draft.BagFullText, value => Edit(d => d with { BagFullText = value }), 40));
        _form.Children.Add(TextField(MapStr.QuestFieldDone, draft.DoneText, value => Edit(d => d with { DoneText = value }), 40));
    }

    private Control Field(MapStr label, string value, Action<string> set)
    {
        var box = GmKit.Box(string.Empty, 170, value);
        box.TextChanged += (_, _) => set(box.Text ?? string.Empty);
        _texts.Add(box);
        return GmKit.Field(Loc.T(label), box);
    }

    private void BuildPrerequisites(QuestDefinition draft)
    {
        for (var i = 0; i < draft.Prerequisites.Count; i++)
        {
            var index = i;
            var prerequisite = draft.Prerequisites[i];
            var text = prerequisite.Kind == PrerequisiteKind.ScriptQuestDone ? Loc.F(MapStr.QuestPrereqScript, prerequisite.Quest) : Loc.F(MapStr.QuestPrereqOriginal, prerequisite.Quest);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new TextBlock { Text = text, FontSize = Tokens.FontSizeBody, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(Tool("\u2715", MapStr.NpcRemove, () => Restructure(d => d with { Prerequisites = d.Prerequisites.Where((_, n) => n != index).ToList() })));
            _form.Children.Add(row);
        }

        var others = _hub.QuestFiles.Select(file => file.Quest).Where(quest => !string.Equals(quest.Id, draft.Id, StringComparison.Ordinal) && draft.Prerequisites.All(item => item.Quest != quest.Id)).ToList();
        if (others.Count > 0)
        {
            var box = new ComboBox { ItemsSource = others.Select(quest => quest.Title.Length > 0 ? $"{quest.Title} ({quest.Id})" : quest.Id).ToList(), SelectedIndex = 0, Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody, MinWidth = 200 };
            var add = GmKit.Plain(Loc.T(MapStr.QuestAddPrereq));
            add.Click += (_, _) =>
            {
                if (box.SelectedIndex < 0) return;
                var chosen = others[box.SelectedIndex].Id;
                Restructure(d => d with { Prerequisites = d.Prerequisites.Append(new QuestPrerequisite(PrerequisiteKind.ScriptQuestDone, chosen)).ToList() });
            };
            _form.Children.Add(GmKit.Line(box, add));
        }

        var original = GmKit.Box(Loc.T(MapStr.QuestOriginalWatermark), 90);
        var addOriginal = GmKit.Plain(Loc.T(MapStr.QuestAddOriginalPrereq));
        addOriginal.Click += (_, _) =>
        {
            var id = (original.Text ?? string.Empty).Trim();
            if (id.Length == 0) return;
            Restructure(d => d with { Prerequisites = d.Prerequisites.Append(new QuestPrerequisite(PrerequisiteKind.OriginalQuestDone, id)).ToList() });
        };
        _form.Children.Add(GmKit.Line(original, addOriginal));
    }

    private Expander BuildStep(int index, QuestStep step)
    {
        var body = new StackPanel { Spacing = 5 };
        body.Children.Add(TextField(MapStr.QuestFieldStepTitle, step.Title, value => EditStep(index, s => s with { Title = value })));
        body.Children.Add(TextField(MapStr.QuestFieldAssign, step.AssignText, value => EditStep(index, s => s with { AssignText = value }), 44));
        body.Children.Add(TextField(MapStr.QuestFieldProgress, step.ProgressText, value => EditStep(index, s => s with { ProgressText = value }), 40));
        body.Children.Add(TextField(MapStr.QuestFieldComplete, step.CompleteText, value => EditStep(index, s => s with { CompleteText = value }), 40));
        body.Children.Add(Heading(MapStr.QuestKillsHeading));
        for (var k = 0; k < step.Kills.Count; k++)
        {
            var kill = k;
            var need = step.Kills[k];
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 2) };
            var picker = new CatalogPicker(text => _hub.FindMonsters(text, CatalogPicker.MaximumResults), choice => EditStep(index, s => s with { Kills = s.Kills.Select((entry, n) => n == kill ? entry with { MonsterId = choice.Id, Label = choice.Name } : entry).ToList() }), need.MonsterId > 0 ? CatalogPicker.Describe(new CatalogChoice(need.MonsterId, _hub.MonsterName(need.MonsterId) ?? need.Label)) : string.Empty);
            _pickers.Add(picker);
            row.Children.Add(picker);
            row.Children.Add(Labelled(MapStr.FieldCount, NumberBox(need.Count, value => EditStep(index, s => s with { Kills = s.Kills.Select((entry, n) => n == kill ? entry with { Count = value } : entry).ToList() }), 56)));
            row.Children.Add(Tool("\u2715", MapStr.NpcRemove, () => Restructure(d => d with { Steps = d.Steps.Select((s, n) => n == index ? s with { Kills = s.Kills.Where((_, m) => m != kill).ToList() } : s).ToList() })));
            body.Children.Add(row);
        }

        var addKill = GmKit.Plain(Loc.T(MapStr.QuestAddKill));
        addKill.HorizontalAlignment = HorizontalAlignment.Left;
        addKill.Click += (_, _) => Restructure(d => d with { Steps = d.Steps.Select((s, n) => n == index ? s with { Kills = s.Kills.Append(new KillNeed(0, 1, string.Empty)).ToList() } : s).ToList() });
        body.Children.Add(addKill);
        body.Children.Add(Heading(MapStr.QuestItemsHeading));
        for (var m = 0; m < step.Items.Count; m++)
        {
            var item = m;
            var need = step.Items[m];
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 2) };
            var picker = new CatalogPicker(text => _hub.FindItems(text, CatalogPicker.MaximumResults), choice => EditStep(index, s => s with { Items = s.Items.Select((entry, n) => n == item ? entry with { ItemId = choice.Id, Label = choice.Name } : entry).ToList() }), need.ItemId > 0 ? CatalogPicker.Describe(new CatalogChoice(need.ItemId, _hub.ItemName(need.ItemId) ?? need.Label)) : string.Empty);
            _pickers.Add(picker);
            row.Children.Add(picker);
            row.Children.Add(Labelled(MapStr.FieldCount, NumberBox(need.Count, value => EditStep(index, s => s with { Items = s.Items.Select((entry, n) => n == item ? entry with { Count = value } : entry).ToList() }), 56)));
            row.Children.Add(Tool("\u2715", MapStr.NpcRemove, () => Restructure(d => d with { Steps = d.Steps.Select((s, n) => n == index ? s with { Items = s.Items.Where((_, o) => o != item).ToList() } : s).ToList() })));
            body.Children.Add(row);
        }

        var addItem = GmKit.Plain(Loc.T(MapStr.QuestAddItem));
        addItem.HorizontalAlignment = HorizontalAlignment.Left;
        addItem.Click += (_, _) => Restructure(d => d with { Steps = d.Steps.Select((s, n) => n == index ? s with { Items = s.Items.Append(new ItemNeed(0, 1, string.Empty)).ToList() } : s).ToList() });
        body.Children.Add(addItem);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        tools.Children.Add(Tool("\u25B2", MapStr.NpcMoveUp, () => Restructure(d => d with { Steps = Move(d.Steps, index, -1) })));
        tools.Children.Add(Tool("\u25BC", MapStr.NpcMoveDown, () => Restructure(d => d with { Steps = Move(d.Steps, index, 1) })));
        tools.Children.Add(Tool("\u2715", MapStr.QuestRemoveStep, () => Restructure(d => d with { Steps = d.Steps.Where((_, n) => n != index).ToList() })));
        body.Children.Add(tools);
        var expander = new Expander { Header = Loc.F(MapStr.QuestStepHeading, index + 1) + (step.Title.Length > 0 ? ": " + step.Title : string.Empty), Content = body, IsExpanded = true, FontSize = Tokens.FontSizeCaption, Background = Tokens.Surface2, Padding = new Thickness(6) };
        _steps.Add(expander);
        return expander;
    }

    private static IReadOnlyList<QuestStep> Move(IReadOnlyList<QuestStep> steps, int index, int delta)
    {
        var target = index + delta;
        if (target < 0 || target >= steps.Count) return steps;
        var copy = steps.ToList();
        (copy[index], copy[target]) = (copy[target], copy[index]);
        return copy;
    }

    private void BuildRewards(QuestDefinition draft)
    {
        var rewards = draft.Rewards;
        _form.Children.Add(GmKit.Line(
            Labelled(MapStr.QuestFieldMoney, NumberBox(rewards.Money, value => Edit(d => d with { Rewards = d.Rewards with { Money = value } }), 90)),
            Labelled(MapStr.QuestFieldExp, NumberBox(rewards.Exp, value => Edit(d => d with { Rewards = d.Rewards with { Exp = value } }), 90)),
            Labelled(MapStr.QuestFieldTm, NumberBox(rewards.TechniqueExp, value => Edit(d => d with { Rewards = d.Rewards with { TechniqueExp = value } }), 90))));
        for (var i = 0; i < rewards.Items.Count; i++)
        {
            var index = i;
            var grant = rewards.Items[i];
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 2) };
            var picker = new CatalogPicker(text => _hub.FindItems(text, CatalogPicker.MaximumResults), choice => Edit(d => d with { Rewards = d.Rewards with { Items = d.Rewards.Items.Select((entry, n) => n == index ? entry with { ItemId = choice.Id, Label = choice.Name } : entry).ToList() } }), grant.ItemId > 0 ? CatalogPicker.Describe(new CatalogChoice(grant.ItemId, _hub.ItemName(grant.ItemId) ?? grant.Label)) : string.Empty);
            _pickers.Add(picker);
            row.Children.Add(picker);
            row.Children.Add(Labelled(MapStr.FieldCount, NumberBox(grant.Count, value => Edit(d => d with { Rewards = d.Rewards with { Items = d.Rewards.Items.Select((entry, n) => n == index ? entry with { Count = value } : entry).ToList() } }), 56)));
            row.Children.Add(Tool("\u2715", MapStr.NpcRemove, () => Restructure(d => d with { Rewards = d.Rewards with { Items = d.Rewards.Items.Where((_, n) => n != index).ToList() } })));
            _form.Children.Add(row);
        }

        var add = GmKit.Plain(Loc.T(MapStr.QuestAddRewardItem));
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) => Restructure(d => d with { Rewards = d.Rewards with { Items = d.Rewards.Items.Append(new ItemGrant(0, 1, string.Empty)).ToList() } });
        _form.Children.Add(add);
    }
}
