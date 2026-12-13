using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed class NpcScriptEditor : StackPanel
{
    private readonly NpcDialogueEditor _editor;
    private readonly TextBox _box = new() { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, FontFamily = Tokens.MonoFont, FontSize = Tokens.FontSizeBody, MinHeight = 220, Padding = new Thickness(6, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _gutter = new() { FontFamily = Tokens.MonoFont, FontSize = Tokens.FontSizeBody, Foreground = Tokens.TextMuted, TextAlignment = TextAlignment.Right, Padding = new Thickness(6, 2), VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel _issues = new() { Spacing = 2 };
    private readonly TextBlock _state = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private bool _syncing;

    public NpcScriptEditor(NpcDialogueEditor editor)
    {
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        Spacing = 4;
        var scroll = new ScrollViewer { Height = 300, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grid.Children.Add(_gutter);
        Grid.SetColumn(_box, 1);
        grid.Children.Add(_box);
        scroll.Content = grid;
        Children.Add(new Border { Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = scroll });
        Children.Add(_state);
        Children.Add(_issues);
        _box.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            _editor.SetText(_box.Text ?? string.Empty);
            Render();
        };
        Refresh();
    }

    public TextBox Box => _box;

    public string GutterText { get; private set; } = string.Empty;

    public string StateText => _state.Text ?? string.Empty;

    public IReadOnlyList<string> IssueLines => _issues.Children.OfType<Button>().Select(line => (line.Content as TextBlock)?.Text ?? string.Empty).ToList();

    public void Refresh()
    {
        if (!string.Equals(_box.Text ?? string.Empty, _editor.Text, StringComparison.Ordinal))
        {
            _syncing = true;
            _box.Text = _editor.Text;
            _syncing = false;
        }

        Render();
    }

    private void Render()
    {
        var lineCount = Math.Max(1, (_editor.Text.Length == 0 ? "" : _editor.Text).Split('\n').Length);
        var errorLines = _editor.Issues.Select(issue => issue.Line).ToHashSet();
        _gutter.Inlines?.Clear();
        _gutter.Text = null;
        var gutter = new System.Text.StringBuilder();
        for (var line = 1; line <= lineCount; line++)
        {
            var bad = errorLines.Contains(line);
            var number = (bad ? "\u25B6 " : string.Empty) + line;
            gutter.Append(number).Append('\n');
            _gutter.Inlines!.Add(new Run(number) { Foreground = bad ? Tokens.Danger : Tokens.TextMuted });
            if (line < lineCount) _gutter.Inlines.Add(new LineBreak());
        }

        GutterText = gutter.ToString();

        _issues.Children.Clear();
        if (_editor.Issues.Count == 0)
        {
            _state.Text = _editor.Text.Length == 0 ? string.Empty : Loc.T(MapStr.ScriptValid);
            _state.Foreground = Tokens.Success;
            return;
        }

        _state.Text = Loc.F(MapStr.ScriptProblems, _editor.Issues.Count);
        _state.Foreground = Tokens.Warning;
        foreach (var issue in _editor.Issues.Take(12))
        {
            var target = issue;
            var button = new Button { Content = new TextBlock { Text = Loc.F(MapStr.ScriptIssueLine, issue.Line, issue.Column, issue.Message), Foreground = Tokens.Danger, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap }, Background = Brushes.Transparent, Padding = new Thickness(2), MinHeight = 0, HorizontalContentAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) => Goto(target);
            _issues.Children.Add(button);
        }
    }

    private void Goto(NpcScriptIssue issue)
    {
        var lines = _editor.Text.Split('\n');
        var offset = 0;
        for (var i = 0; i < Math.Min(issue.Line - 1, lines.Length); i++) offset += lines[i].Length + 1;
        _box.CaretIndex = Math.Min(_editor.Text.Length, offset + Math.Max(0, issue.Column - 1));
        _box.Focus();
    }
}
