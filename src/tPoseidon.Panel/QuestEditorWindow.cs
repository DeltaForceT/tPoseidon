using Avalonia;
using Avalonia.Controls;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Quests;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed class QuestEditorWindow : GameWindow
{
    public QuestEditorWindow(QuestEditor editor, NpcEditorHub hub)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(hub);
        Title = Loc.T(MapStr.QuestEditorHeading);
        Width = 1180;
        Height = 760;
        MinWidth = 820;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        Icon = PanelAssets.WindowIcon();
        Panel = new QuestEditorPanel(editor, hub);
        Panel.CloseRequested += Close;
        Panel.DeletedQuest += _ => Close();
        Content = Panel;
    }

    public QuestEditorPanel Panel { get; }
}

public sealed class QuestChartWindow : GameWindow
{
    public QuestChartWindow(NpcEditorHub hub, Action<string> editQuest, FlowGraph? graph = null, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(editQuest);
        Title = title ?? Loc.T(MapStr.QuestChartTitle);
        Width = 1000;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        Icon = PanelAssets.WindowIcon();
        Chart = new FlowChartView();
        Chart.SetGraph(graph ?? hub.QuestChart(), Loc.T(MapStr.FlowEmptyQuestChart));
        var info = new TextBlock { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, Margin = new Thickness(8, 4), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        Info = info;
        Chart.NodeClicked += node =>
        {
            info.Text = node.Problem ?? (node.Detail.Length > 0 ? node.Title + " - " + node.Detail : node.Title);
            if (node.QuestId is { Length: > 0 } id && hub.Quests?.Find(id) is not null) editQuest(id);
        };
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(info);
        Grid.SetRow(Chart, 1);
        grid.Children.Add(Chart);
        Content = grid;
    }

    public FlowChartView Chart { get; }

    public TextBlock Info { get; }
}
