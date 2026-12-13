using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Quests;

namespace tPoseidon.Panel;

public sealed class FlowChartView : ScrollViewer
{
    private const double Pad = 12;

    private readonly Canvas _canvas = new();
    private readonly Dictionary<string, Border> _boxes = [];
    private readonly TextBlock _empty = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
    private FlowGraph? _graph;
    private string? _selected;

    public FlowChartView()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        Background = Tokens.Surface0;
        var host = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _canvas.HorizontalAlignment = HorizontalAlignment.Left;
        _canvas.VerticalAlignment = VerticalAlignment.Top;
        host.Children.Add(_canvas);
        host.Children.Add(_empty);
        _empty.VerticalAlignment = VerticalAlignment.Top;
        _empty.HorizontalAlignment = HorizontalAlignment.Left;
        Content = host;
    }

    public event Action<FlowNode>? NodeClicked;

    public FlowGraph? Graph => _graph;

    public FlowNode? Selected => _selected is null ? null : _graph?.Find(_selected);

    public IReadOnlyDictionary<string, Border> Boxes => _boxes;

    public int EdgeCount => _canvas.Children.OfType<Path>().Count();

    public void SetGraph(FlowGraph? graph, string? emptyText = null)
    {
        _graph = graph;
        _boxes.Clear();
        _canvas.Children.Clear();
        _empty.IsVisible = graph is null || graph.Nodes.Count == 0;
        _empty.Text = emptyText ?? string.Empty;
        if (graph is null)
        {
            _canvas.Width = 0;
            _canvas.Height = 0;
            return;
        }

        _canvas.Width = graph.Width + Pad * 2;
        _canvas.Height = graph.Height + Pad * 2;
        foreach (var edge in graph.Edges) DrawEdge(graph, edge);
        foreach (var node in graph.Nodes) DrawNode(node);
        ScrollToHome();
    }

    public void Select(string? nodeId)
    {
        _selected = nodeId;
        foreach (var (id, box) in _boxes) box.BorderThickness = new Thickness(id == _selected ? 3 : 1);
    }

    public void Click(string nodeId)
    {
        if (_graph?.Find(nodeId) is not { } node) return;
        Select(nodeId);
        NodeClicked?.Invoke(node);
    }

    private static (double X, double Y) Origin(FlowNode node)
    {
        var (x, y) = FlowGraph.Position(node);
        return (x + Pad, y + Pad);
    }

    private void DrawEdge(FlowGraph graph, FlowEdge edge)
    {
        var from = graph.Find(edge.From)!;
        var to = graph.Find(edge.To)!;
        var (fx, fy) = Origin(from);
        var (tx, ty) = Origin(to);
        var start = new Point(fx + FlowGraph.NodeWidth, fy + FlowGraph.NodeHeight / 2.0);
        var end = new Point(tx, ty + FlowGraph.NodeHeight / 2.0);
        var middle = (start.X + end.X) / 2;
        var figure = new PathFigure { StartPoint = start, IsClosed = false };
        figure.Segments = [new BezierSegment { Point1 = new Point(middle, start.Y), Point2 = new Point(middle, end.Y), Point3 = end }];
        var path = new Path { Data = new PathGeometry { Figures = [figure] }, Stroke = Tokens.TextMuted, StrokeThickness = 1.4 };
        _canvas.Children.Add(path);
        var arrow = new Polygon { Points = [end, new Point(end.X - 7, end.Y - 4), new Point(end.X - 7, end.Y + 4)], Fill = Tokens.TextMuted };
        _canvas.Children.Add(arrow);
        if (edge.Label.Length == 0) return;
        var label = new TextBlock { Text = edge.Label, FontSize = Tokens.FontSizeCaption - 1, Foreground = Tokens.TextSecondary, Background = Tokens.Surface0 };
        Canvas.SetLeft(label, middle - 14);
        Canvas.SetTop(label, (start.Y + end.Y) / 2 - 8);
        _canvas.Children.Add(label);
    }

    private void DrawNode(FlowNode node)
    {
        var (x, y) = Origin(node);
        var title = new TextBlock { Text = node.Title, FontSize = Tokens.FontSizeCaption, FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis };
        var detail = new TextBlock { Text = node.Detail, FontSize = Tokens.FontSizeCaption - 1, Foreground = Tokens.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis };
        var stack = new StackPanel { Spacing = 1, Children = { title, detail } };
        var box = new Border
        {
            Width = FlowGraph.NodeWidth,
            Height = FlowGraph.NodeHeight,
            Background = Fill(node.Kind),
            BorderBrush = node.Problem is null ? Tokens.BorderSubtle : Tokens.Danger,
            BorderThickness = new Thickness(node.Problem is null ? 1 : 2),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 5),
            Child = stack,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Tag = node.Id,
        };
        ToolTip.SetTip(box, node.Problem ?? (node.Detail.Length > 0 ? node.Title + "\n" + node.Detail : node.Title));
        box.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left) Click(node.Id);
        };
        Canvas.SetLeft(box, x);
        Canvas.SetTop(box, y);
        _canvas.Children.Add(box);
        _boxes[node.Id] = box;
    }

    private static IBrush Fill(FlowNodeKind kind) => kind switch
    {
        FlowNodeKind.Start or FlowNodeKind.Npc => Tokens.AccentSoft,
        FlowNodeKind.Menu or FlowNodeKind.Option or FlowNodeKind.Condition => Tokens.InfoTint,
        FlowNodeKind.Action or FlowNodeKind.Reward or FlowNodeKind.Item => Tokens.SuccessTint,
        FlowNodeKind.Service or FlowNodeKind.Require => Tokens.WarningTint,
        FlowNodeKind.Quest or FlowNodeKind.Step or FlowNodeKind.Monster => Tokens.Surface3,
        FlowNodeKind.Terminal or FlowNodeKind.Finish => Tokens.Surface1,
        _ => Tokens.Surface2,
    };
}
