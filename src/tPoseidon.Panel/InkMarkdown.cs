using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace tPoseidon.Panel;

public sealed class InkText : TextBlock
{
    private static readonly Lazy<Cursor> Hand = new(() => new Cursor(StandardCursorType.Hand));
    private static readonly IBrush CodeBackground = new SolidColorBrush(Color.FromArgb(34, 70, 40, 10));

    private readonly List<(int Start, int End, Uri Target)> _links = [];
    private Point _pressed;

    public InkText()
    {
        TextWrapping = TextWrapping.Wrap;
        FontFamily = InkPalette.Body;
        FontSize = 16;
        Foreground = InkPalette.Ink;
        LineHeight = 22;
    }

    public event Action<Uri>? LinkActivated;

    public IReadOnlyList<Uri> Links => _links.Select(l => l.Target).ToList();

    public void Fill(string markdown, FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        Inlines?.Clear();
        Inlines ??= [];
        _links.Clear();
        var offset = 0;
        foreach (var span in MarkdownDocument.Spans(markdown))
        {
            var run = new Run(span.Text) { FontWeight = weight, FontStyle = style };
            switch (span.Kind)
            {
                case MarkdownSpanKind.Bold:
                    run.FontWeight = FontWeight.Bold;
                    break;
                case MarkdownSpanKind.Italic:
                    run.FontStyle = FontStyle.Italic;
                    break;
                case MarkdownSpanKind.Code:
                    run.FontFamily = Tokens.MonoFont;
                    run.FontSize = FontSize * 0.88;
                    run.Background = CodeBackground;
                    break;
                case MarkdownSpanKind.Link:
                    run.Foreground = InkPalette.Link;
                    run.TextDecorations = Avalonia.Media.TextDecorations.Underline;
                    if (span.Url is { } url && Uri.TryCreate(url, UriKind.Absolute, out var target) && IsOpenable(target))
                    {
                        _links.Add((offset, offset + span.Text.Length, target));
                    }

                    break;
            }

            if (span.Strong && span.Kind is MarkdownSpanKind.Text or MarkdownSpanKind.Link or MarkdownSpanKind.Code)
            {
                run.FontWeight = FontWeight.Bold;
            }

            Inlines.Add(run);
            offset += span.Text.Length;
        }
    }

    public static bool IsOpenable(Uri target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Scheme is "http" or "https";
    }

    public Uri? LinkAt(Point point)
    {
        if (_links.Count == 0 || TextLayout is not { } layout)
        {
            return null;
        }

        var hit = layout.HitTestPoint(point);
        if (!hit.IsInside)
        {
            return null;
        }

        foreach (var (start, end, target) in _links)
        {
            if (hit.TextPosition >= start && hit.TextPosition < end)
            {
                return target;
            }
        }

        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = LinkAt(e.GetPosition(this)) is null ? null : Hand.Value;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Cursor = null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _pressed = e.GetPosition(this);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var point = e.GetPosition(this);
        if (e.InitialPressMouseButton == MouseButton.Left && Math.Abs(point.X - _pressed.X) < 4 && Math.Abs(point.Y - _pressed.Y) < 4 && LinkAt(point) is { } target)
        {
            LinkActivated?.Invoke(target);
            e.Handled = true;
        }
    }
}

public static class InkMarkdown
{
    private const double Diamond = 7;

    public static Control Build(MarkdownDocument document, Action<Uri> openLink, bool skipTitle = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(openLink);
        var stack = new StackPanel { Spacing = 0 };
        var skipped = !skipTitle;
        foreach (var block in document.Blocks)
        {
            if (!skipped && block.Kind == MarkdownBlockKind.Heading && block.Level == 1)
            {
                skipped = true;
                continue;
            }

            stack.Children.Add(Render(block, openLink));
        }

        return stack;
    }

    public static Control Render(MarkdownBlock block, Action<Uri> openLink)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(openLink);
        return block.Kind switch
        {
            MarkdownBlockKind.Heading => Heading(block, openLink),
            MarkdownBlockKind.Bullet => Item(block, Bullet(), openLink),
            MarkdownBlockKind.Numbered => Item(block, Number(block.Marker), openLink),
            MarkdownBlockKind.Rule => Rule(),
            _ => Paragraph(block.Text, openLink),
        };
    }

    private static InkText Text(string markdown, Action<Uri> openLink, FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal)
    {
        var text = new InkText();
        text.Fill(markdown, weight, style);
        text.LinkActivated += openLink;
        return text;
    }

    private static InkText Paragraph(string markdown, Action<Uri> openLink)
    {
        var text = Text(markdown, openLink);
        text.Margin = new Thickness(0, 0, 0, 9);
        return text;
    }

    private static InkText Heading(MarkdownBlock block, Action<Uri> openLink)
    {
        var text = Text(block.Text, openLink, FontWeight.Bold);
        switch (block.Level)
        {
            case 1:
                text.FontFamily = InkPalette.Heading;
                text.FontSize = 24;
                text.LineHeight = 31;
                text.Margin = new Thickness(0, 6, 0, 10);
                break;
            case 2:
                text.FontFamily = InkPalette.Heading;
                text.FontSize = 18;
                text.LineHeight = 25;
                text.Margin = new Thickness(0, 16, 0, 6);
                break;
            case 3:
                text.FontSize = 17;
                text.LineHeight = 22;
                text.Margin = new Thickness(0, 12, 0, 4);
                break;
            default:
                text.FontSize = 15;
                text.FontStyle = FontStyle.Italic;
                text.Margin = new Thickness(0, 8, 0, 3);
                break;
        }

        text.Foreground = block.Level >= 4 ? InkPalette.Caption : InkPalette.Title;
        return text;
    }

    private static Grid Item(MarkdownBlock block, Control marker, Action<Uri> openLink)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(block.Level * 20, 0, 0, 5) };
        marker.Width = 22;
        marker.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(marker);
        var text = Text(block.Text, openLink);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private static Polygon Bullet() =>
        new Polygon
        {
            Points = [new Point(Diamond / 2, 0), new Point(Diamond, Diamond / 2), new Point(Diamond / 2, Diamond), new Point(0, Diamond / 2)],
            Fill = InkPalette.Wax,
            Stroke = InkPalette.WaxDark,
            StrokeThickness = 0.8,
            Width = Diamond,
            Height = Diamond,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(3, 8, 0, 0),
        };

    private static TextBlock Number(string marker) =>
        new TextBlock { Text = marker, FontFamily = InkPalette.Body, FontSize = 16, LineHeight = 22, FontWeight = FontWeight.Bold, Foreground = InkPalette.Title };

    private static Border Rule() =>
        new Border
        {
            Height = 1.5,
            Margin = new Thickness(0, 10, 0, 12),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops = [new GradientStop(Color.Parse("#008A6232"), 0), new GradientStop(Color.Parse("#E08A6232"), 0.5), new GradientStop(Color.Parse("#008A6232"), 1)],
            },
        };
}
