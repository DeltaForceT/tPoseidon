using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using tPoseidon.Core.MapEdit;

namespace tPoseidon.Panel;

public sealed class CatalogPicker : Button
{
    public const int MaximumResults = 60;

    private readonly Func<string, IReadOnlyList<CatalogChoice>> _search;
    private readonly Action<CatalogChoice> _picked;
    private readonly TextBox _filter = GmKit.Box(Loc.T(MapStr.QuestPickPlaceholder), 220);
    private readonly ListBox _list = new() { MaxHeight = 220, Width = 260, FontSize = Tokens.FontSizeCaption };
    private readonly Flyout _flyout = new();
    private IReadOnlyList<CatalogChoice> _results = [];

    public CatalogPicker(Func<string, IReadOnlyList<CatalogChoice>> search, Action<CatalogChoice> picked, string current)
    {
        _search = search ?? throw new ArgumentNullException(nameof(search));
        _picked = picked ?? throw new ArgumentNullException(nameof(picked));
        Content = current.Length > 0 ? current : Loc.T(MapStr.QuestPick);
        Padding = new Thickness(8, 0);
        MinHeight = 0;
        Height = 22;
        MinWidth = 120;
        MaxWidth = 220;
        HorizontalContentAlignment = HorizontalAlignment.Left;
        FontSize = Tokens.FontSizeBody;
        var stack = new StackPanel { Spacing = 4, Children = { _filter, _list } };
        _flyout.Content = stack;
        Flyout = _flyout;
        _filter.TextChanged += (_, _) => Refresh();
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedIndex >= 0 && _list.SelectedIndex < _results.Count) Pick(_results[_list.SelectedIndex]);
        };
        _flyout.Opened += (_, _) =>
        {
            _filter.Text = string.Empty;
            Refresh();
            _filter.Focus();
        };
    }

    protected override Type StyleKeyOverride => typeof(Button);

    public IReadOnlyList<CatalogChoice> Results => _results;

    public TextBox Filter => _filter;

    public ListBox List => _list;

    public void Pick(CatalogChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        Content = Describe(choice);
        _flyout.Hide();
        _picked(choice);
    }

    public static string Describe(CatalogChoice choice) => choice.Name + " (" + choice.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";

    public void Refresh()
    {
        _results = _search(_filter.Text ?? string.Empty).Take(MaximumResults).ToList();
        _list.ItemsSource = _results.Select(Describe).ToList();
        _list.SelectedIndex = -1;
    }
}
