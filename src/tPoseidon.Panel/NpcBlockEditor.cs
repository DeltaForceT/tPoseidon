using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Game.Scripting.Lang;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Quests;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed class NpcBlockEditor : StackPanel
{
    public const string DragFormat = "tposeidon/npc-block";
    private const string NewPrefix = "new:";
    private const string MovePrefix = "move:";

    private static readonly ConditionKind[] ConditionKinds = Enum.GetValues<ConditionKind>();

    private readonly NpcDialogueEditor _editor;
    private readonly NpcEditorHub _hub;
    private readonly IReadOnlyList<ShopSellerEntry> _sellers;
    private readonly List<TextBox> _texts = [];
    private readonly List<Border> _dropZones = [];

    public NpcBlockEditor(NpcDialogueEditor editor, NpcEditorHub hub, IReadOnlyList<ShopSellerEntry> sellers)
    {
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _sellers = sellers ?? throw new ArgumentNullException(nameof(sellers));
        Spacing = 4;
        Rebuild();
    }

    public event Action<string>? EditQuestRequested;

    public IReadOnlyList<TextBox> TextBoxes => _texts;

    public IReadOnlyList<Border> DropZones => _dropZones;

    public static string NewPayload(BlockKind kind) => NewPrefix + kind;

    public static string MovePayload(IReadOnlyList<int> listPath, int index) => MovePrefix + string.Join(",", listPath) + "|" + index.ToString(CultureInfo.InvariantCulture);

    public void Rebuild()
    {
        Children.Clear();
        _texts.Clear();
        _dropZones.Clear();
        Children.Add(BuildList(NpcBlockTree.Root, _editor.Body));
    }

    public void Drop(string payload, IReadOnlyList<int> listPath, int index)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var body = _editor.Body;
        if (payload.StartsWith(NewPrefix, StringComparison.Ordinal) && Enum.TryParse<BlockKind>(payload[NewPrefix.Length..], out var kind))
        {
            Commit(NpcBlockTree.Insert(body, listPath, index, NpcBlockKinds.Create(kind)));
            return;
        }

        if (!payload.StartsWith(MovePrefix, StringComparison.Ordinal)) return;
        var parts = payload[MovePrefix.Length..].Split('|');
        if (parts.Length != 2 || !int.TryParse(parts[1], out var from)) return;
        var path = parts[0].Length == 0 ? [] : parts[0].Split(',').Select(int.Parse).ToArray();
        Commit(NpcBlockTree.Move(body, path, from, listPath, index));
    }

    public void Append(BlockKind kind) => Drop(NewPayload(kind), NpcBlockTree.Root, _editor.Body.Count);

    private void Commit(IReadOnlyList<NpcBlock> body)
    {
        _editor.SetBody(body);
        Rebuild();
    }

    private void Edit(IReadOnlyList<int> listPath, int index, NpcBlock block) => _editor.SetBody(NpcBlockTree.Replace(_editor.Body, listPath, index, block));

    private void Change<T>(IReadOnlyList<int> listPath, int index, Func<T, T> change)
        where T : NpcBlock
    {
        if (NpcBlockTree.ListAt(_editor.Body, listPath)[index] is T live) Edit(listPath, index, change(live));
    }

    private StackPanel BuildList(IReadOnlyList<int> listPath, IReadOnlyList<NpcBlock> blocks)
    {
        var stack = new StackPanel { Spacing = 3 };
        for (var i = 0; i < blocks.Count; i++)
        {
            stack.Children.Add(Zone(listPath, i, thin: true));
            stack.Children.Add(Card(listPath, i, blocks[i]));
        }

        stack.Children.Add(Zone(listPath, blocks.Count, thin: blocks.Count > 0));
        return stack;
    }

    private Border Zone(IReadOnlyList<int> listPath, int index, bool thin)
    {
        var label = new TextBlock { Text = Loc.T(MapStr.NpcDropHere), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = !thin };
        var zone = new Border { Height = thin ? 6 : 26, Background = Brushes.Transparent, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(thin ? 0 : 1), CornerRadius = new CornerRadius(4), Child = label, Tag = new ZoneAddress(listPath, index) };
        DragDrop.SetAllowDrop(zone, true);
        zone.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            var accepts = e.Data.Contains(DragFormat);
            e.DragEffects = accepts ? DragDropEffects.Move : DragDropEffects.None;
            zone.Background = accepts ? Tokens.AccentSoft : Brushes.Transparent;
            e.Handled = true;
        });
        zone.AddHandler(DragDrop.DragLeaveEvent, (_, _) => zone.Background = Brushes.Transparent);
        zone.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            zone.Background = Brushes.Transparent;
            if (e.Data.Get(DragFormat) is string payload) Drop(payload, listPath, index);
            e.Handled = true;
        });
        _dropZones.Add(zone);
        return zone;
    }

    public sealed record ZoneAddress(IReadOnlyList<int> ListPath, int Index);

    private static IBrush Strip(NpcBlock block) => block switch
    {
        SayBlock or TellBlock => Tokens.Accent,
        MenuBlock or IfBlock or NextBlock => Tokens.Frame,
        GiveMoneyBlock or GiveMyShopCashBlock or TakeMyShopCashBlock or GiveExpBlock or GiveTmBlock or GiveItemBlock or TakeMoneyBlock or TakeItemBlock or SetQuestStateBlock or SetVariableBlock or QuestBlock => Tokens.Success,
        OpenFunctionBlock or OpenShopBlock or WarpBlock => Tokens.Orange,
        _ => Tokens.TextMuted,
    };

    private Border Card(IReadOnlyList<int> listPath, int index, NpcBlock block)
    {
        var kind = NpcBlockKinds.KindOf(block);
        var title = new TextBlock { Text = "\u22EE\u22EE " + Loc.T(KindName(kind)), FontWeight = FontWeight.SemiBold, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary };
        var handle = new Border { Background = Brushes.Transparent, Child = title, Cursor = new Cursor(StandardCursorType.SizeAll), Padding = new Thickness(0, 2) };
        Source(handle, () => MovePayload(listPath, index));
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(handle);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        tools.Children.Add(Tool("\u25B2", MapStr.NpcMoveUp, () => MoveBy(listPath, index, -1)));
        tools.Children.Add(Tool("\u25BC", MapStr.NpcMoveDown, () => MoveBy(listPath, index, 1)));
        tools.Children.Add(Tool("\u2715", MapStr.NpcRemove, () => Commit(NpcBlockTree.Remove(_editor.Body, listPath, index))));
        Grid.SetColumn(tools, 1);
        header.Children.Add(tools);
        var body = new StackPanel { Spacing = 3 };
        body.Children.Add(header);
        Fields(body, listPath, index, block);
        return new Border
        {
            Background = Tokens.Surface2,
            BorderBrush = Tokens.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 4, 6, 5),
            Child = new Border { BorderBrush = Strip(block), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(7, 0, 0, 0), Child = body },
        };
    }

    private void MoveBy(IReadOnlyList<int> listPath, int index, int delta) => Commit(NpcBlockTree.MoveBy(_editor.Body, listPath, index, delta));

    private static Button Tool(string glyph, MapStr tip, Action click)
    {
        var button = new Button { Content = glyph, Padding = new Thickness(5, 0), MinHeight = 0, MinWidth = 0, Height = 20, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
        button.Classes.Add("flat");
        ToolTip.SetTip(button, Loc.T(tip));
        button.Click += (_, _) => click();
        return button;
    }

    private static void Source(Control control, Func<string> payload)
    {
        Point? start = null;
        control.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) start = e.GetPosition(control);
        };
        control.PointerReleased += (_, _) => start = null;
        control.PointerMoved += async (_, e) =>
        {
            if (start is not { } from || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;
            var now = e.GetPosition(control);
            if (Math.Abs(now.X - from.X) + Math.Abs(now.Y - from.Y) < PreviewDrag.StartDistance) return;
            start = null;
            var data = new DataObject();
            data.Set(DragFormat, payload());
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
        };
    }

    public static void PaletteSource(Control control, BlockKind kind) => Source(control, () => NewPayload(kind));

    public static MapStr KindName(BlockKind kind) => kind switch
    {
        BlockKind.Say => MapStr.BlockSay,
        BlockKind.Next => MapStr.BlockNext,
        BlockKind.Menu => MapStr.BlockMenu,
        BlockKind.Condition => MapStr.BlockCondition,
        BlockKind.GiveMoney => MapStr.BlockGiveMoney,
        BlockKind.TakeMoney => MapStr.BlockTakeMoney,
        BlockKind.GiveMyShopCash => MapStr.BlockGiveMyShopCash,
        BlockKind.TakeMyShopCash => MapStr.BlockTakeMyShopCash,
        BlockKind.GiveExp => MapStr.BlockGiveExp,
        BlockKind.GiveTm => MapStr.BlockGiveTm,
        BlockKind.GiveItem => MapStr.BlockGiveItem,
        BlockKind.TakeItem => MapStr.BlockTakeItem,
        BlockKind.Quest => MapStr.BlockQuest,
        BlockKind.SetQuestState => MapStr.BlockSetQuest,
        BlockKind.SetVariable => MapStr.BlockSetVariable,
        BlockKind.Warp => MapStr.BlockWarp,
        BlockKind.Tell => MapStr.BlockTell,
        BlockKind.OpenFunction => MapStr.BlockFunction,
        BlockKind.OpenShop => MapStr.BlockShop,
        BlockKind.Close => MapStr.BlockClose,
        BlockKind.End => MapStr.BlockEnd,
        _ => MapStr.BlockFallback,
    };

    private TextBox Text(string value, Action<string> set, MapStr? watermark = null, double width = double.NaN)
    {
        var box = GmKit.Box(watermark is { } key ? Loc.T(key) : string.Empty, width, value);
        box.TextChanged += (_, _) => set(box.Text ?? string.Empty);
        _texts.Add(box);
        return box;
    }

    private static TextBox Number(long value, Action<long> set, double width = 78)
    {
        var box = GmKit.Box(string.Empty, width, value.ToString(CultureInfo.InvariantCulture));
        box.TextChanged += (_, _) =>
        {
            var valid = long.TryParse(box.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0;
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

    private void Fields(StackPanel body, IReadOnlyList<int> listPath, int index, NpcBlock block)
    {
        void Put(NpcBlock changed) => Edit(listPath, index, changed);
        switch (block)
        {
            case SayBlock say:
                var speech = Text(say.Text, value => Put(new SayBlock(value)), MapStr.FieldSpeechHint);
                body.Children.Add(speech);
                break;
            case TellBlock tell:
                body.Children.Add(Text(tell.Text, value => Put(new TellBlock(value)), MapStr.FieldSpeechHint));
                break;
            case MenuBlock menu:
                MenuFields(body, listPath, index, menu);
                break;
            case IfBlock branch:
                body.Children.Add(ConditionRow(branch.Condition, condition => Change<IfBlock>(listPath, index, live => live with { Condition = condition })));
                body.Children.Add(Nested(MapStr.BlockThen, [.. listPath, index, 0], branch.Then));
                body.Children.Add(Nested(MapStr.BlockElse, [.. listPath, index, 1], branch.Else));
                break;
            case GiveMoneyBlock give:
                body.Children.Add(Labelled(MapStr.FieldAmount, Number(give.Amount, value => Put(new GiveMoneyBlock(value)))));
                break;
            case TakeMoneyBlock take:
                body.Children.Add(Labelled(MapStr.FieldAmount, Number(take.Amount, value => Put(new TakeMoneyBlock(value)))));
                break;
            case GiveMyShopCashBlock cash:
                body.Children.Add(Labelled(MapStr.FieldAmount, Number(cash.Amount, value => Put(new GiveMyShopCashBlock(value)))));
                break;
            case TakeMyShopCashBlock cash:
                body.Children.Add(Labelled(MapStr.FieldAmount, Number(cash.Amount, value => Put(new TakeMyShopCashBlock(value)))));
                break;
            case GiveExpBlock exp:
                body.Children.Add(Labelled(MapStr.FieldAmount, Number(exp.Amount, value => Put(new GiveExpBlock(value)))));
                break;
            case GiveTmBlock tm:
                body.Children.Add(Labelled(MapStr.FieldAmount, Number(tm.Amount, value => Put(new GiveTmBlock(value)))));
                break;
            case GiveItemBlock item:
                body.Children.Add(ItemRow(item.ItemId, item.Count, (id, count) => Put(new GiveItemBlock(id, Math.Max(1, count)))));
                break;
            case TakeItemBlock item:
                body.Children.Add(ItemRow(item.ItemId, item.Count, (id, count) => Put(new TakeItemBlock(id, Math.Max(1, count)))));
                break;
            case QuestBlock questCall:
                body.Children.Add(QuestRow(questCall, changed => Put(changed)));
                break;
            case SetQuestStateBlock quest:
                body.Children.Add(Row(Labelled(MapStr.FieldQuest, Text(quest.Quest, value => Change<SetQuestStateBlock>(listPath, index, live => live with { Quest = value }), null, 140)), Labelled(MapStr.FieldState, Number(quest.State, value => Change<SetQuestStateBlock>(listPath, index, live => live with { State = value }), 56))));
                break;
            case SetVariableBlock variable:
                body.Children.Add(VariableRow(variable, change => Change(listPath, index, change)));
                break;
            case WarpBlock warp:
                body.Children.Add(Row(
                    Labelled(MapStr.FieldMap, Number(warp.Map, value => Change<WarpBlock>(listPath, index, live => live with { Map = value }), 60)),
                    Labelled(MapStr.FieldX, Number(warp.X, value => Change<WarpBlock>(listPath, index, live => live with { X = value }), 60)),
                    Labelled(MapStr.FieldY, Number(warp.Y, value => Change<WarpBlock>(listPath, index, live => live with { Y = value }), 60))));
                break;
            case OpenFunctionBlock function:
                body.Children.Add(FunctionRow(function, changed => Put(changed)));
                break;
            case OpenShopBlock shop:
                body.Children.Add(ShopRow(shop, changed => Put(changed)));
                break;
        }
    }

    private static WrapPanel Row(params Control[] controls)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var control in controls) row.Children.Add(control);
        return row;
    }

    private StackPanel Nested(MapStr title, IReadOnlyList<int> listPath, IReadOnlyList<NpcBlock> blocks)
    {
        var stack = new StackPanel { Spacing = 2, Margin = new Thickness(10, 2, 0, 0) };
        stack.Children.Add(new TextBlock { Text = Loc.T(title), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary });
        stack.Children.Add(BuildList(listPath, blocks));
        return stack;
    }

    private void MenuFields(StackPanel body, IReadOnlyList<int> listPath, int index, MenuBlock menu)
    {
        for (var i = 0; i < menu.Options.Count; i++)
        {
            var optionIndex = i;
            var option = menu.Options[i];
            void PutOption(Func<MenuOptionBlock, MenuOptionBlock> change) => Change<MenuBlock>(listPath, index, live => new MenuBlock(live.Options.Select((entry, n) => n == optionIndex ? change(entry) : entry).ToList()));
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            header.Children.Add(new TextBlock { Text = "\u25C6 ", Foreground = Tokens.Frame, VerticalAlignment = VerticalAlignment.Center });
            var label = Text(option.Label, value => PutOption(live => live with { Label = value }), MapStr.FieldOptionHint);
            Grid.SetColumn(label, 1);
            header.Children.Add(label);
            var remove = Tool("\u2715", MapStr.NpcRemoveOption, () =>
            {
                var remaining = menu.Options.Where((_, n) => n != optionIndex).ToList();
                Commit(remaining.Count == 0 ? NpcBlockTree.Remove(_editor.Body, listPath, index) : NpcBlockTree.Replace(_editor.Body, listPath, index, new MenuBlock(remaining)));
            });
            Grid.SetColumn(remove, 2);
            header.Children.Add(remove);
            var holder = new StackPanel { Spacing = 2, Margin = new Thickness(0, 2, 0, 2) };
            holder.Children.Add(header);
            var only = new CheckBox { Content = Loc.T(MapStr.FieldOnlyWhen), IsChecked = option.Condition is not null, FontSize = Tokens.FontSizeCaption, MinHeight = 0, Padding = new Thickness(6, 0) };
            only.IsCheckedChanged += (_, _) =>
            {
                PutOption(live => live with { Condition = only.IsChecked == true ? new NpcCondition(ConditionKind.Level, string.Empty, ">=", 1) : null });
                Rebuild();
            };
            holder.Children.Add(only);
            if (option.Condition is { } condition) holder.Children.Add(ConditionRow(condition, changed => PutOption(live => live with { Condition = changed })));
            holder.Children.Add(Nested(MapStr.BlockOption, [.. listPath, index, optionIndex], option.Body));
            body.Children.Add(new Border { Background = Tokens.Surface1, CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 3), Child = holder });
        }

        var add = GmKit.Plain(Loc.T(MapStr.NpcAddOption));
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) => Commit(NpcBlockTree.Replace(_editor.Body, listPath, index, new MenuBlock(menu.Options.Append(new MenuOptionBlock(Loc.T(MapStr.BlockOption), null, [])).ToList())));
        body.Children.Add(add);
    }

    private StackPanel QuestRow(QuestBlock block, Action<NpcBlock> put)
    {
        var files = _hub.QuestFiles;
        var labels = files.Select(file => file.Quest.Title.Length > 0 ? $"{file.Quest.Title} ({file.Quest.Id})" : file.Quest.Id).ToList();
        var selected = files.ToList().FindIndex(file => file.Quest.Id == block.QuestId);
        if (selected < 0 && block.QuestId.Length > 0)
        {
            labels.Add(Loc.F(MapStr.FieldQuestMissing, block.QuestId));
            selected = labels.Count - 1;
        }

        var combo = new ComboBox { ItemsSource = labels, SelectedIndex = selected, Height = 22, MinHeight = 0, MinWidth = 220, FontSize = Tokens.FontSizeBody };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0 && combo.SelectedIndex < files.Count && files[combo.SelectedIndex].Quest.Id != block.QuestId) put(new QuestBlock(files[combo.SelectedIndex].Quest.Id));
        };
        var edit = GmKit.Plain(Loc.T(MapStr.QuestEditButton));
        edit.IsEnabled = files.Any(file => file.Quest.Id == block.QuestId);
        edit.Click += (_, _) => EditQuestRequested?.Invoke(block.QuestId);
        var holder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        holder.Children.Add(Labelled(MapStr.FieldQuest, combo));
        holder.Children.Add(edit);
        if (files.Count == 0) holder.Children.Add(new TextBlock { Text = Loc.T(MapStr.QuestNoneSaved), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Warning, VerticalAlignment = VerticalAlignment.Center });
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(holder);
        return stack;
    }

    private WrapPanel ItemRow(long itemId, long count, Action<long, long> set)
    {
        var name = new TextBlock { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Text = _hub.ItemName(itemId) ?? Loc.T(MapStr.FieldItemUnknown) };
        var id = itemId;
        var amount = count;
        var idBox = Number(itemId, value =>
        {
            id = value;
            name.Text = _hub.ItemName(value) ?? Loc.T(MapStr.FieldItemUnknown);
            set(id, amount);
        });
        var countBox = Number(count, value =>
        {
            amount = value;
            set(id, amount);
        }, 56);
        return Row(Labelled(MapStr.FieldItem, idBox), name, new TextBlock { Width = 8 }, Labelled(MapStr.FieldCount, countBox));
    }

    private WrapPanel VariableRow(SetVariableBlock variable, Action<Func<SetVariableBlock, SetVariableBlock>> change)
    {
        var scope = new ComboBox { ItemsSource = new[] { "char", "account", "server" }, SelectedIndex = (int)variable.Scope, Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody };
        scope.SelectionChanged += (_, _) =>
        {
            if (scope.SelectedIndex >= 0) change(live => live with { Scope = (VariableScope)scope.SelectedIndex });
        };
        return Row(scope, new TextBlock { Width = 6 }, Text(variable.Name, value => change(live => live with { Name = value }), MapStr.FieldVariable, 110), new TextBlock { Text = " = ", VerticalAlignment = VerticalAlignment.Center }, Number(variable.Value, value => change(live => live with { Value = value }), 56));
    }

    private static StackPanel FunctionRow(OpenFunctionBlock function, Action<NpcBlock> put)
    {
        var services = NpcServices.All.Where(service => !service.IsShop).ToList();
        var names = services.Select(service => Loc.T(service.Name)).ToList();
        var known = services.FindIndex(service => service.Function == function.Function);
        if (known < 0) names.Add(Loc.F(MapStr.FieldFunctionOther, function.Function));
        var box = new ComboBox { ItemsSource = names, SelectedIndex = known < 0 ? names.Count - 1 : known, Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0 && box.SelectedIndex < services.Count) put(new OpenFunctionBlock(services[box.SelectedIndex].Function, null));
        };
        return Labelled(MapStr.FieldFunction, box);
    }

    private StackPanel ShopRow(OpenShopBlock shop, Action<NpcBlock> put)
    {
        var holder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (_sellers.Count > 0)
        {
            var labels = _sellers.Select(seller => $"{seller.Name} ({seller.NpcType})").ToList();
            var selected = _sellers.ToList().FindIndex(seller => seller.NpcType == shop.NpcType);
            if (selected < 0) labels.Add(Loc.F(MapStr.FieldSellerOther, shop.NpcType));
            var combo = new ComboBox { ItemsSource = labels, SelectedIndex = selected < 0 ? labels.Count - 1 : selected, Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex >= 0 && combo.SelectedIndex < _sellers.Count) put(new OpenShopBlock(_sellers[combo.SelectedIndex].NpcType));
            };
            holder.Children.Add(Labelled(MapStr.FieldSeller, combo));
        }
        else
        {
            holder.Children.Add(Labelled(MapStr.FieldSellerType, Number(shop.NpcType, value => put(new OpenShopBlock(Math.Max(1, value))), 70)));
            holder.Children.Add(new TextBlock { Text = Loc.T(MapStr.ServiceNoSeller), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Warning, VerticalAlignment = VerticalAlignment.Center });
        }

        return holder;
    }

    private Border ConditionRow(NpcCondition condition, Action<NpcCondition> put)
    {
        var current = condition;
        var kind = new ComboBox { ItemsSource = ConditionKinds.Select(item => Loc.T(ConditionName(item))).ToList(), SelectedIndex = Array.IndexOf(ConditionKinds, condition.Kind), Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(kind);
        var needsSubject = condition.Kind is ConditionKind.ItemCount or ConditionKind.QuestState or ConditionKind.QuestDone or ConditionKind.QuestActive or ConditionKind.Variable;
        if (needsSubject)
        {
            row.Children.Add(Text(condition.Subject, value => put(current = current with { Subject = value }), MapStr.FieldSubject, 100));
        }

        if (condition.IsFlag)
        {
            var yes = new ComboBox { ItemsSource = new[] { Loc.T(MapStr.Yes), Loc.T(MapStr.No) }, SelectedIndex = condition.Value == 0 ? 1 : 0, Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody };
            yes.SelectionChanged += (_, _) => put(current = current with { Value = yes.SelectedIndex == 1 ? 0 : 1 });
            row.Children.Add(yes);
        }
        else
        {
            var op = new ComboBox { ItemsSource = NpcCondition.Comparisons, SelectedIndex = Math.Max(0, NpcCondition.Comparisons.ToList().IndexOf(condition.Op)), Height = 22, MinHeight = 0, FontSize = Tokens.FontSizeBody };
            op.SelectionChanged += (_, _) =>
            {
                if (op.SelectedIndex >= 0) put(current = current with { Op = NpcCondition.Comparisons[op.SelectedIndex] });
            };
            row.Children.Add(op);
            row.Children.Add(Number(condition.Value, value => put(current = current with { Value = value }), 70));
        }

        kind.SelectionChanged += (_, _) =>
        {
            if (kind.SelectedIndex < 0 || ConditionKinds[kind.SelectedIndex] == current.Kind) return;
            var selected = ConditionKinds[kind.SelectedIndex];
            var flag = selected is ConditionKind.QuestDone or ConditionKind.QuestActive;
            var subject = selected switch
            {
                ConditionKind.ItemCount or ConditionKind.QuestDone or ConditionKind.QuestActive => "1",
                ConditionKind.QuestState => "quest",
                ConditionKind.Variable => "char.value",
                _ => string.Empty,
            };
            put(new NpcCondition(selected, subject, flag ? "==" : ">=", 1));
            Rebuild();
        };
        return new Border { Child = row, Margin = new Thickness(0, 1) };
    }

    public static MapStr ConditionName(ConditionKind kind) => kind switch
    {
        ConditionKind.Level => MapStr.CondLevel,
        ConditionKind.TechniqueLevel => MapStr.CondTm,
        ConditionKind.JobTier => MapStr.CondJob,
        ConditionKind.Money => MapStr.CondMoney,
        ConditionKind.ItemCount => MapStr.CondItem,
        ConditionKind.QuestState => MapStr.CondQuestState,
        ConditionKind.QuestDone => MapStr.CondQuestDone,
        ConditionKind.QuestActive => MapStr.CondQuestActive,
        _ => MapStr.CondVariable,
    };
}
