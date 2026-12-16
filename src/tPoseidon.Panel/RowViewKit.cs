using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

internal static class RowViewKit
{
    public static int? ParseNumber(string? text) => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    public static TextBox FieldBox(double width) => new() { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = width };

    public static void Place(Grid grid, Control control, int column, int row)
    {
        control.Margin = new Thickness(0, 0, 6, 3);
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    public static void SetText(TextBox box, string value)
    {
        if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal) && !box.IsFocused)
        {
            box.Text = value;
        }
    }

    public static void Wire(TextBox box, Action<string> commit)
    {
        box.LostFocus += (_, _) => commit(box.Text ?? string.Empty);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                commit(box.Text ?? string.Empty);
            }
        };
    }

    public static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    public static StackPanel Pick(Control search, params Control[] actions)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(search);
        foreach (var action in actions)
        {
            row.Children.Add(action);
        }

        return row;
    }

    public static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        foreach (var control in controls)
        {
            row.Children.Add(control);
        }

        return row;
    }

    public static Control PickRow(ItemListItem? item, Func<tPoseidon.Core.ClientArt.ClientArtLibrary?> art)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        if (item is null)
        {
            return row;
        }

        row.Children.Add(new GmPictureSlot(art, 28, 1, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null));
        row.Children.Add(new TextBlock { Text = Loc.F(Str.RecipeEdPickLine, item.Name, item.Id), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        return row;
    }
}

public sealed class CurveChart : Control
{
    private GrowthCurve? _curve;

    public CurveChart()
    {
        Height = 150;
        MinWidth = 320;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
    }

    public GrowthCurve? Curve
    {
        get => _curve;
        set
        {
            _curve = value;
            InvalidateVisual();
        }
    }

    public double Highest => _curve is null || _curve.Ids.Count == 0 ? 0 : Math.Max(_curve.Original.Max(), _curve.Current.Max());

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var area = new Rect(0, 0, Bounds.Width, Bounds.Height);
        context.DrawRectangle(Tokens.Surface1, new Pen(Tokens.BorderSubtle, 1), area);
        if (_curve is null || _curve.Ids.Count < 2)
        {
            return;
        }

        var top = Highest;
        var low = Math.Min(_curve.Original.Min(), _curve.Current.Min());
        var span = Math.Max(top - low, 1e-9);
        var first = _curve.Ids[0];
        var width = Math.Max(_curve.Ids[^1] - first, 1);
        Point At(int index, double value) => new(4 + (_curve.Ids[index] - first) / (double)width * (Bounds.Width - 8), Bounds.Height - 4 - (value - low) / span * (Bounds.Height - 8));
        Draw(context, _curve.Original, At, new Pen(Tokens.TextMuted, 1.5));
        Draw(context, _curve.Current, At, new Pen(Tokens.Accent, 2));
    }

    private static void Draw(DrawingContext context, IReadOnlyList<double> values, Func<int, double, Point> at, Pen pen)
    {
        var geometry = new StreamGeometry();
        using (var open = geometry.Open())
        {
            open.BeginFigure(at(0, values[0]), false);
            for (var index = 1; index < values.Count; index++)
            {
                open.LineTo(at(index, values[index]));
            }

            open.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }
}
