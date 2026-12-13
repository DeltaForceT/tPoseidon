using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using tPoseidon.Localization;

namespace tPoseidon.Ui;

public interface ILocalized
{
    IEnumerable<Visual> LocalizedRoots { get; }
}

public static class LocBinding
{
    private static readonly object Gate = new();
    private static readonly Dictionary<Type, AvaloniaProperty[]> TextProperties = [];

    public static void Apply(Visual root)
    {
        ArgumentNullException.ThrowIfNull(root);
        foreach (var visual in root.GetSelfAndVisualDescendants())
        {
            Update(visual);
            UpdateFont(visual);
            if (visual is TextBlock { Inlines: { Count: > 0 } inlines })
            {
                foreach (var inline in inlines.OfType<Run>())
                {
                    Update(inline);
                }
            }

            if (visual is ItemsControl { ItemsSource: null } items && items.Items.Count > 0)
            {
                UpdateItems(items);
            }
            else if (visual is ItemsControl { ItemsSource: IList<string> source } sourced)
            {
                UpdateSource(sourced, source);
            }
        }
    }

    public static void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        void Handler() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Apply(window);
            if (window is ILocalized localized)
            {
                foreach (var root in localized.LocalizedRoots)
                {
                    Apply(root);
                }
            }
        });
        window.Opened += (_, _) => Loc.Changed += Handler;
        window.Closed += (_, _) => Loc.Changed -= Handler;
    }

    public static void ApplyAll()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            foreach (var window in desktop.Windows)
            {
                Apply(window);
            }
        }
    }

    private static void UpdateSource(ItemsControl items, IList<string> source)
    {
        if (!source.Any(Loc.IsTracked))
        {
            return;
        }

        var fresh = source.Select(text => Loc.Refresh(text) ?? text).ToList();
        var selected = (items as SelectingItemsControl)?.SelectedIndex ?? -1;
        items.ItemsSource = fresh;
        if (items is SelectingItemsControl selecting && selected >= 0)
        {
            selecting.SelectedIndex = selected;
        }
    }

    private static void UpdateFont(Visual visual)
    {
        var fresh = Tokens.UiFont;
        switch (visual)
        {
            case TemplatedControl templated when templated.FontFamily.Name.StartsWith(Tokens.UiFontBase, StringComparison.Ordinal) && templated.FontFamily != fresh:
                templated.FontFamily = fresh;
                break;
            case TextBlock block when block.FontFamily.Name.StartsWith(Tokens.UiFontBase, StringComparison.Ordinal) && block.FontFamily != fresh:
                block.FontFamily = fresh;
                break;
        }
    }

    private static void UpdateItems(ItemsControl items)
    {
        for (var index = 0; index < items.Items.Count; index++)
        {
            if (items.Items[index] is string text && Loc.Refresh(text) is { } fresh)
            {
                var selected = (items as SelectingItemsControl)?.SelectedIndex ?? -1;
                items.Items[index] = fresh;
                if (items is SelectingItemsControl selecting && selected >= 0)
                {
                    selecting.SelectedIndex = selected;
                }
            }
        }
    }

    private static void Update(AvaloniaObject target)
    {
        foreach (var property in PropertiesOf(target.GetType()))
        {
            if (target.GetValue(property) is string text && Loc.Refresh(text) is { } fresh)
            {
                target.SetValue(property, fresh);
            }
        }
    }

    private static AvaloniaProperty[] PropertiesOf(Type type)
    {
        lock (Gate)
        {
            if (TextProperties.TryGetValue(type, out var cached))
            {
                return cached;
            }

            var found = AvaloniaPropertyRegistry.Instance.GetRegistered(type)
                .Where(property => !property.IsReadOnly && (property.PropertyType == typeof(string) || property.PropertyType == typeof(object)))
                .Append(ToolTip.TipProperty)
                .Distinct()
                .ToArray();
            TextProperties[type] = found;
            return found;
        }
    }
}
