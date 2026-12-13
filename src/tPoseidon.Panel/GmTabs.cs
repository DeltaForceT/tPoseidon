using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;

namespace tPoseidon.Panel;

public sealed class GmTab
{
    public GmTab(string title, params Control[] sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        Title = title;
        Body = new StackPanel { Spacing = 10 };
        foreach (var section in sections)
        {
            Body.Children.Add(section);
        }
    }

    public string Title { get; }

    public StackPanel Body { get; }

    public IEnumerable<string> Actions => Body.GetLogicalDescendants().OfType<Button>().Select(button => button.Content as string).OfType<string>();
}

public sealed class GmTabs : StackPanel
{
    private readonly List<(GmTab Tab, ToggleButton Chip)> _tabs = [];

    public GmTabs(Control? pinned, params GmTab[] tabs)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        Spacing = 10;
        var chips = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var tab in tabs)
        {
            var chip = new ToggleButton { Content = tab.Title, Height = GameSkin.ControlHeight + 4, MinHeight = 0, Padding = new Thickness(12, 0), Margin = new Thickness(0, 0, 4, 4), VerticalContentAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary };
            chip.Classes.Add("chip");
            chip.Click += (_, _) => Show(tab.Title);
            chips.Children.Add(chip);
            _tabs.Add((tab, chip));
        }

        if (pinned is not null)
        {
            Children.Add(pinned);
        }

        if (tabs.Length > 1)
        {
            Children.Add(chips);
        }

        foreach (var tab in tabs)
        {
            Children.Add(tab.Body);
        }

        Show(tabs[0].Title);
    }

    public IReadOnlyList<GmTab> Tabs => _tabs.Select(entry => entry.Tab).ToList();

    public string Current { get; private set; } = string.Empty;

    public ToggleButton Chip(string title) => _tabs.Single(entry => entry.Tab.Title == title).Chip;

    public void Show(string title)
    {
        if (_tabs.TrueForAll(entry => entry.Tab.Title != title))
        {
            throw new ArgumentException(title, nameof(title));
        }

        Current = title;
        foreach (var (tab, chip) in _tabs)
        {
            chip.IsChecked = tab.Title == title;
            tab.Body.IsVisible = tab.Title == title;
        }
    }
}
