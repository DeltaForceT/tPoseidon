using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Quests;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed class NpcPanel : Border
{
    private readonly MapEditorModel _model;
    private readonly NpcEditorHub _hub;
    private readonly MapPropertiesPanel _properties;
    private readonly Image _portrait = new() { Width = 96, Height = 96, Stretch = Stretch.Uniform };
    private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, FontSize = Tokens.FontSizeBody + 2, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _info = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _origin = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _note = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _feedback = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly NpcPreviewView _preview = new();
    private readonly ToggleButton _easyButton = new() { Content = Loc.T(MapStr.NpcModeEasy), Padding = new Thickness(12, 3), MinHeight = 0, FontSize = Tokens.FontSizeCaption };
    private readonly ToggleButton _scriptButton = new() { Content = Loc.T(MapStr.NpcModeScript), Padding = new Thickness(12, 3), MinHeight = 0, FontSize = Tokens.FontSizeCaption };
    private readonly ToggleButton _flowButton = new() { Content = Loc.T(MapStr.NpcModeFlow), Padding = new Thickness(12, 3), MinHeight = 0, FontSize = Tokens.FontSizeCaption };
    private readonly StackPanel _questList = new() { Spacing = 3 };
    private readonly FlowChartView _flow = new() { Height = 380 };
    private readonly TextBlock _flowInfo = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly Button _flowEdit = GmKit.Plain(Loc.T(MapStr.QuestEditButton));
    private readonly Button _flowWindow = GmKit.Plain(Loc.T(MapStr.FlowOpenWindow));
    private bool _flowOn;
    private string? _flowQuest;
    private readonly Button _save = GmKit.Plain(Loc.T(MapStr.NpcSave), primary: true);
    private readonly Button _discard = GmKit.Plain(Loc.T(MapStr.NpcDiscard));
    private readonly Button _delete = GmKit.Plain(Loc.T(MapStr.NpcDelete));
    private readonly ContentControl _content = new();
    private readonly Expander _details;
    private readonly Dictionary<NpcServiceKind, CheckBox> _serviceBoxes = [];
    private NpcDialogueEditor? _editor;
    private SceneItem? _item;
    private NpcBlockEditor? _blocks;
    private NpcScriptEditor? _scriptEditor;
    private ComboBox? _sellerBox;
    private IReadOnlyList<ShopSellerEntry> _sellers = [];
    private bool _syncing;

    public NpcPanel(MapEditorModel model, NpcEditorHub hub, MapPropertiesPanel properties)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _properties = properties ?? throw new ArgumentNullException(nameof(properties));
        Background = Tokens.Surface1;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(10, 8);
        _easyButton.Click += (_, _) => Switch(EditorMode.Easy);
        _scriptButton.Click += (_, _) => Switch(EditorMode.Script);
        _flowButton.Click += (_, _) => ToggleFlow();
        _flow.NodeClicked += OnFlowNode;
        _flowEdit.IsVisible = false;
        _flowWindow.Click += (_, _) => OpenFlowWindow();
        _flowEdit.Click += (_, _) =>
        {
            if (_flowQuest is { } id) OpenQuest(id);
        };
        _save.Click += (_, _) => Save();
        _discard.Click += (_, _) => Discard();
        _delete.Click += (_, _) => Delete();
        ToolTip.SetTip(_save, Loc.T(MapStr.NpcSaveTip));
        ToolTip.SetTip(_delete, Loc.T(MapStr.NpcDeleteTip));
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 0, 0, 4) };
        head.Children.Add(new Border { Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(2), Child = _portrait, Margin = new Thickness(0, 0, 10, 0) });
        var meta = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { _name, _info, _origin } };
        Grid.SetColumn(meta, 1);
        head.Children.Add(meta);
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 6, 0, 4), Children = { _easyButton, _scriptButton, _flowButton } };
        var actions = GmKit.Line(_save, _discard, _delete);
        _details = new Expander { Header = Loc.T(MapStr.NpcPositionHeading), FontSize = Tokens.FontSizeCaption };
        var stack = new StackPanel { Spacing = 5 };
        stack.Children.Add(new TextBlock { Text = Loc.T(MapStr.NpcHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        stack.Children.Add(head);
        stack.Children.Add(_preview);
        stack.Children.Add(modes);
        stack.Children.Add(_note);
        stack.Children.Add(_content);
        stack.Children.Add(actions);
        stack.Children.Add(_feedback);
        stack.Children.Add(_details);
        Child = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    public void AttachProperties() => _details.Content = _properties;

    public void DetachProperties() => _details.Content = null;

    public NpcDialogueEditor? Editor => _editor;

    public NpcBlockEditor? Blocks => _blocks;

    public NpcScriptEditor? ScriptEditor => _scriptEditor;

    public NpcPreviewView Preview => _preview;

    public ToggleButton EasyButton => _easyButton;

    public ToggleButton ScriptButton => _scriptButton;

    public ToggleButton FlowButton => _flowButton;

    public FlowChartView FlowChart => _flow;

    public StackPanel QuestList => _questList;

    public QuestEditorWindow? QuestWindow { get; private set; }

    public Button FlowEditButton => _flowEdit;

    public string FlowInfoText => _flowInfo.Text ?? string.Empty;

    public Button SaveButton => _save;

    public Button DiscardButton => _discard;

    public Button DeleteButton => _delete;

    public IReadOnlyDictionary<NpcServiceKind, CheckBox> ServiceBoxes => _serviceBoxes;

    public ComboBox? SellerBox => _sellerBox;

    public string NoteText => _note.Text ?? string.Empty;

    public string OriginText => _origin.Text ?? string.Empty;

    public string FeedbackText => _feedback.Text ?? string.Empty;

    public string NameText => _name.Text ?? string.Empty;

    public string InfoText => _info.Text ?? string.Empty;

    public bool HasPortrait => _portrait.Source is not null;

    public Avalonia.Controls.Panel? PaletteHost { get; private set; }

    public void Show(SceneItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Npc is not { } npc) return;
        if (_editor is not null) _editor.Changed -= OnChanged;
        _item = item;
        _editor = _hub.For(npc, item.SpriteFile);
        _editor.Changed += OnChanged;
        _sellers = _model.CurrentMap is { } map ? _hub.Sellers(map) : [];
        _name.Text = npc.Name;
        _info.Text = Loc.F(MapStr.NpcInfoLine, npc.Type, npc.MapId, npc.X, npc.Y);
        _portrait.Source = _model.SpriteOf(item) is { } sprite ? GmBitmaps.Of(sprite.Picture) : null;
        _feedback.Text = string.Empty;
        _preview.Bind(() => _editor!.Text, npc.Name, () => _editor!.Extras);
        BuildContent();
        Sync();
    }

    private void OnChanged()
    {
        _preview.Rebuild();
        _scriptEditor?.Refresh();
        RefreshFlow();
        Sync();
    }

    private void ToggleFlow()
    {
        _flowOn = !_flowOn;
        BuildContent();
        Sync();
    }

    private void OnFlowNode(FlowNode node)
    {
        _flowInfo.Text = node.Problem ?? (node.Detail.Length > 0 ? node.Title + " - " + node.Detail : node.Title);
        _flowQuest = node.QuestId is { Length: > 0 } id && _hub.Quests?.Find(id) is not null ? id : null;
        _flowEdit.IsVisible = _flowQuest is not null;
    }

    private void RefreshFlow()
    {
        if (_editor is null || !_flowOn) return;
        _flowQuest = null;
        _flowEdit.IsVisible = false;
        _flowInfo.Text = string.Empty;
        if (!_editor.InBlockSet)
        {
            _flow.SetGraph(null, Loc.T(MapStr.FlowCustom));
            return;
        }

        _flow.SetGraph(_hub.NpcChart(_item?.Npc?.Name ?? _editor.Target.Name, _editor.Body), Loc.T(MapStr.FlowEmptyChart));
    }

    public void OpenQuest(string id)
    {
        if (_hub.OpenQuest(id) is { } editor) ShowQuestEditor(editor, attach: false);
        else _feedback.Text = Loc.F(MapStr.QuestMissingFile, id);
    }

    public void NewQuest()
    {
        if (_item?.Npc is not { } npc) return;
        var id = _hub.SuggestQuestId(npc);
        if (_hub.NewQuest(id) is not { } editor)
        {
            _feedback.Text = Loc.T(MapStr.QuestNoStore);
            return;
        }

        editor.Update(_ => QuestDefinition.Blank(id) with
        {
            Title = Loc.T(MapStr.NpcQuestTitle),
            OfferText = Loc.T(MapStr.NpcQuestOffer),
            DoneText = Loc.T(MapStr.NpcQuestDone),
            ThanksText = Loc.T(MapStr.NpcQuestThanks),
            BagFullText = Loc.T(MapStr.QuestDefaultBagFull),
            RequirementText = Loc.T(MapStr.QuestDefaultRequirement),
            Steps = [new QuestStep(string.Empty, Loc.T(MapStr.QuestDefaultAssign), Loc.T(MapStr.NpcQuestProgress), string.Empty, [], [])],
        });
        ShowQuestEditor(editor, attach: true);
    }

    public void AttachQuest(string id)
    {
        if (_hub.Quests?.Find(id) is not { } file || _editor is null) return;
        if (AttachedQuests().Contains(id, StringComparer.Ordinal)) return;
        AddOption(new MenuOptionBlock(file.Quest.Title.Length > 0 ? file.Quest.Title : id, null, [new QuestBlock(id)]));
    }

    private List<string> AttachedQuests()
    {
        var ids = new List<string>();
        if (_editor is not null) Collect(_editor.Body, ids);
        return ids;
    }

    private static void Collect(IReadOnlyList<NpcBlock> body, List<string> ids)
    {
        foreach (var block in body)
        {
            switch (block)
            {
                case QuestBlock quest:
                    ids.Add(quest.QuestId);
                    break;
                case MenuBlock menu:
                    foreach (var option in menu.Options) Collect(option.Body, ids);
                    break;
                case IfBlock branch:
                    Collect(branch.Then, ids);
                    Collect(branch.Else, ids);
                    break;
            }
        }
    }

    public event Action<QuestEditorWindow>? QuestWindowOpened;

    private void ShowQuestEditor(QuestEditor editor, bool attach)
    {
        var window = new QuestEditorWindow(editor, _hub);
        QuestWindow = window;
        window.Closed += (_, _) =>
        {
            QuestWindow = null;
            if (!editor.IsNew)
            {
                if (attach) AttachQuest(editor.Draft.Id);
                else _editor?.Recheck();
            }

            _blocks?.Rebuild();
            Sync();
        };
        if (TopLevel.GetTopLevel(this) is Window owner) window.Show(owner);
        else window.Show();
        QuestWindowOpened?.Invoke(window);
    }

    public QuestChartWindow? FlowWindow { get; private set; }

    public void OpenFlowWindow()
    {
        if (_flow.Graph is null) return;
        var window = new QuestChartWindow(_hub, OpenQuest, _flow.Graph, _item?.Npc?.Name ?? _editor?.Target.Name);
        FlowWindow = window;
        window.Closed += (_, _) => FlowWindow = null;
        if (TopLevel.GetTopLevel(this) is Window owner) window.Show(owner);
        else window.Show();
    }

    public void OpenChart()
    {
        var window = new QuestChartWindow(_hub, OpenQuest);
        if (TopLevel.GetTopLevel(this) is Window owner) window.Show(owner);
        else window.Show();
    }

    private void RefreshQuests()
    {
        _questList.Children.Clear();
        foreach (var id in AttachedQuests().Distinct(StringComparer.Ordinal))
        {
            var found = _hub.Quests?.Find(id);
            var title = found is null ? Loc.F(MapStr.FieldQuestMissing, id) : found.Quest.Title.Length > 0 ? found.Quest.Title : id;
            var open = GmKit.Plain(Loc.T(MapStr.QuestEditButton));
            open.IsEnabled = found is not null;
            var captured = id;
            open.Click += (_, _) => OpenQuest(captured);
            _questList.Children.Add(GmKit.Line(new TextBlock { Text = title, FontSize = Tokens.FontSizeBody, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6), Foreground = found is null ? Tokens.Warning : Tokens.TextPrimary }, open));
        }

        if (_questList.Children.Count == 0) _questList.Children.Add(GmKit.Hint(Loc.T(MapStr.QuestNoneAttached)));
    }

    private void Switch(EditorMode mode)
    {
        if (_editor is null) return;
        _flowOn = false;
        if (!_editor.SwitchTo(mode)) _feedback.Text = Loc.T(MapStr.NpcCannotSwitch);
        else _feedback.Text = string.Empty;
        BuildContent();
        Sync();
    }

    private void Save()
    {
        if (_editor is null) return;
        var outcome = _editor.Save();
        if (outcome.Error is not null) _feedback.Text = Loc.F(MapStr.NpcSaveFailed, outcome.Error);
        else if (outcome.Path is null) _feedback.Text = _editor.Issues.Count > 0 ? Loc.T(MapStr.NpcSaveBlocked) : Loc.T(MapStr.NpcNothingToSave);
        else _feedback.Text = Loc.F(MapStr.NpcSaved, Path.GetFileName(outcome.Path));
        Sync();
    }

    private void Discard()
    {
        if (_item is null || _item.Npc is not { } npc) return;
        _hub.Forget(npc);
        Show(_item);
        _feedback.Text = Loc.T(MapStr.NpcDiscarded);
    }

    private void Delete()
    {
        if (_editor is null || _item is null || _item.Npc is not { } npc) return;
        var outcome = _editor.Delete();
        if (outcome.Error is not null)
        {
            _feedback.Text = Loc.F(MapStr.NpcSaveFailed, outcome.Error);
            return;
        }

        _hub.Forget(npc);
        Show(_item);
        _feedback.Text = Loc.T(MapStr.NpcDeleted);
    }

    private void Sync()
    {
        if (_editor is null) return;
        _syncing = true;
        _easyButton.IsChecked = !_flowOn && _editor.Mode == EditorMode.Easy;
        _scriptButton.IsChecked = !_flowOn && _editor.Mode == EditorMode.Script;
        _flowButton.IsChecked = _flowOn;
        RefreshQuests();
        _save.IsEnabled = _editor.CanSave;
        _discard.IsEnabled = _editor.Dirty;
        _delete.IsEnabled = _editor.FilePath is not null;
        _origin.Text = OriginLine(_editor);
        _note.Text = _editor.InBlockSet ? (_editor.Origin == ScriptOrigin.Original && _editor.ImportedHandBack > 0 ? Loc.F(MapStr.NpcImportNote, _editor.ImportedHandBack) : string.Empty) : Loc.F(MapStr.NpcStatusCustom, Reason(_editor.Read));
        _note.Foreground = _editor.InBlockSet ? Tokens.TextSecondary : Tokens.Warning;
        foreach (var (kind, box) in _serviceBoxes) box.IsChecked = NpcServices.Has(_editor.Body, NpcServices.Of(kind));
        if (_sellerBox is not null && NpcServices.ShopOf(_editor.Body) is { } seller)
        {
            var index = _sellers.ToList().FindIndex(entry => entry.NpcType == seller);
            if (index >= 0) _sellerBox.SelectedIndex = index;
        }

        _syncing = false;
    }

    private static string OriginLine(NpcDialogueEditor editor)
    {
        var line = editor.Origin switch
        {
            ScriptOrigin.Original => Loc.T(MapStr.NpcStatusOriginal),
            ScriptOrigin.NoDialogue => Loc.T(MapStr.NpcStatusNoDialogue),
            _ => Loc.F(MapStr.NpcStatusSaved, editor.FilePath is null ? string.Empty : Path.GetFileName(editor.FilePath)),
        };
        return editor.Dirty && editor.Origin == ScriptOrigin.Saved ? line + " - " + Loc.T(MapStr.NpcStatusUnsaved) : line;
    }

    public static string Reason(NpcScriptReadResult read) => read.Failure switch
    {
        NpcScriptReadFailure.Syntax => Loc.F(MapStr.NpcReasonSyntax, read.Line),
        NpcScriptReadFailure.NoDeclaration => Loc.T(MapStr.NpcReasonNoDeclaration),
        NpcScriptReadFailure.ManyDeclarations => Loc.F(MapStr.NpcReasonMany, read.Line),
        NpcScriptReadFailure.OtherDeclaration => Loc.F(MapStr.NpcReasonOther, read.Line),
        NpcScriptReadFailure.Statement => Loc.F(MapStr.NpcReasonStatement, read.Line),
        NpcScriptReadFailure.Expression => Loc.F(MapStr.NpcReasonExpression, read.Line),
        NpcScriptReadFailure.Condition => Loc.F(MapStr.NpcReasonCondition, read.Line),
        _ => string.Empty,
    };

    private void BuildContent()
    {
        if (_editor is null) return;
        _serviceBoxes.Clear();
        _sellerBox = null;
        _blocks = null;
        _scriptEditor = null;
        if (_flowOn)
        {
            RefreshFlow();
            var holder = new StackPanel { Spacing = 4 };
            holder.Children.Add(new TextBlock { Text = Loc.T(MapStr.FlowChartHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
            holder.Children.Add(GmKit.Hint(Loc.T(MapStr.FlowChartHint)));
            Detach(_flow);
            Detach(_flowInfo);
            Detach(_flowEdit);
            Detach(_flowWindow);
            holder.Children.Add(new Border { Child = _flow, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), ClipToBounds = true });
            holder.Children.Add(_flowInfo);
            holder.Children.Add(_flowEdit);
            holder.Children.Add(_flowWindow);
            _content.Content = holder;
            return;
        }

        if (_editor.Mode == EditorMode.Script)
        {
            _scriptEditor = new NpcScriptEditor(_editor);
            _content.Content = _scriptEditor;
            return;
        }

        _blocks = new NpcBlockEditor(_editor, _hub, _sellers);
        _blocks.EditQuestRequested += OpenQuest;
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(Services());
        stack.Children.Add(Quick());
        stack.Children.Add(Palette());
        stack.Children.Add(new TextBlock { Text = Loc.T(MapStr.NpcBlocksHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        stack.Children.Add(_blocks);
        _content.Content = stack;
    }

    private StackPanel Services()
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var service in NpcServices.All)
        {
            var current = service;
            var box = new CheckBox { Content = Loc.T(service.Name), FontSize = Tokens.FontSizeCaption, MinHeight = 0, Padding = new Thickness(6, 0), Margin = new Thickness(0, 0, 6, 2) };
            box.IsCheckedChanged += (_, _) =>
            {
                if (_syncing || _editor is null) return;
                var on = box.IsChecked == true;
                _editor.SetBody(NpcServices.Set(_editor.Body, current, on, ChosenSeller()));
                _blocks?.Rebuild();
            };
            _serviceBoxes[service.Kind] = box;
            wrap.Children.Add(box);
        }

        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(new TextBlock { Text = Loc.T(MapStr.NpcServicesHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        stack.Children.Add(wrap);
        if (_sellers.Count > 0)
        {
            _sellerBox = new ComboBox { ItemsSource = _sellers.Select(seller => $"{seller.Name} ({seller.NpcType})").ToList(), SelectedIndex = 0, Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody };
            _sellerBox.SelectionChanged += (_, _) =>
            {
                if (_syncing || _editor is null || _sellerBox.SelectedIndex < 0 || !NpcServices.Has(_editor.Body, NpcServices.Of(NpcServiceKind.Shop))) return;
                _editor.SetBody(NpcServices.Set(_editor.Body, NpcServices.Of(NpcServiceKind.Shop), true, ChosenSeller()));
                _blocks?.Rebuild();
            };
            stack.Children.Add(GmKit.Line(new TextBlock { Text = Loc.T(MapStr.FieldSeller), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) }, _sellerBox));
        }
        else
        {
            stack.Children.Add(GmKit.Hint(Loc.T(MapStr.ServiceNoSeller)));
        }

        return stack;
    }

    private long ChosenSeller() => _sellerBox is { SelectedIndex: >= 0 } box && box.SelectedIndex < _sellers.Count ? _sellers[box.SelectedIndex].NpcType : 1;

    private StackPanel Quick()
    {
        var reward = GmKit.Plain(Loc.T(MapStr.NpcAddReward));
        reward.Click += (_, _) => AddOption(new MenuOptionBlock(Loc.T(MapStr.NpcRewardLabel), null, [new SayBlock(Loc.T(MapStr.NpcRewardText)), new GiveMoneyBlock(1000), new GiveExpBlock(1000), new CloseBlock()]));
        var quest = GmKit.Plain(Loc.T(MapStr.NpcAddQuest));
        quest.Click += (_, _) => NewQuest();
        var chart = GmKit.Plain(Loc.T(MapStr.QuestOpenChart));
        chart.Click += (_, _) => OpenChart();
        ToolTip.SetTip(chart, Loc.T(MapStr.QuestOpenChartTip));
        ToolTip.SetTip(reward, Loc.T(MapStr.NpcAddRewardTip));
        ToolTip.SetTip(quest, Loc.T(MapStr.NpcAddQuestTip));
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(new TextBlock { Text = Loc.T(MapStr.NpcQuestsHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        stack.Children.Add(GmKit.Line(reward, quest, chart));
        stack.Children.Add(AttachRow());
        Detach(_questList);
        stack.Children.Add(_questList);
        return stack;
    }

    private static void Detach(Control control)
    {
        switch (control.Parent)
        {
            case Avalonia.Controls.Panel parent:
                parent.Children.Remove(control);
                break;
            case Decorator decorator:
                decorator.Child = null;
                break;
            case ContentControl holder:
                holder.Content = null;
                break;
        }
    }

    private Control AttachRow()
    {
        var available = _hub.QuestFiles.Select(file => file.Quest).Where(quest => !AttachedQuests().Contains(quest.Id, StringComparer.Ordinal)).ToList();
        if (available.Count == 0) return new Border();
        var box = new ComboBox { ItemsSource = available.Select(quest => quest.Title.Length > 0 ? $"{quest.Title} ({quest.Id})" : quest.Id).ToList(), SelectedIndex = 0, Height = 22, MinHeight = 0, MinWidth = 220, FontSize = Tokens.FontSizeBody };
        var attach = GmKit.Plain(Loc.T(MapStr.QuestAttach));
        attach.Click += (_, _) =>
        {
            if (box.SelectedIndex >= 0 && box.SelectedIndex < available.Count) AttachQuest(available[box.SelectedIndex].Id);
        };
        AttachBox = box;
        return GmKit.Line(box, attach);
    }

    public ComboBox? AttachBox { get; private set; }

    public void AddOption(MenuOptionBlock option)
    {
        if (_editor is null) return;
        _editor.SetBody(NpcQuestTemplate.Add(_editor.Body, option));
        _blocks?.Rebuild();
    }

    private StackPanel Palette()
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var kind in NpcBlockKinds.Palette)
        {
            var current = kind;
            var chip = new Border { Background = Tokens.Surface2, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 4), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Tag = kind };
            chip.Child = new TextBlock { Text = Loc.T(NpcBlockEditor.KindName(kind)), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextPrimary };
            NpcBlockEditor.PaletteSource(chip, kind);
            chip.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left && _blocks is { } blocks) blocks.Append(current);
            };
            wrap.Children.Add(chip);
        }

        PaletteHost = wrap;
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(new TextBlock { Text = Loc.T(MapStr.NpcPaletteHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        stack.Children.Add(GmKit.Hint(Loc.T(MapStr.NpcPaletteHint)));
        stack.Children.Add(wrap);
        return stack;
    }
}
