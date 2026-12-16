using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace tPoseidon.Panel;

public static class PreviewDrag
{
    public const string Format = "tposeidon/shop-goods";
    public const string FashionFormat = "tposeidon/fashion";
    public const string StockFormat = "tposeidon/shop-stock";
    public const string ListedFormat = "tposeidon/shop-listed";
    public const double StartDistance = 6;

    public static string Join(IEnumerable<int> codes) => string.Join(',', codes.Select(code => code.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    public static IReadOnlyList<int> Split(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var code) ? code : (int?)null)
            .OfType<int>()
            .ToList();

    public static void Source(Control control, Func<string?> payload, string format = Format, bool afterSelection = false)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(payload);
        Point? start = null;
        control.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            {
                start = e.GetPosition(control);
            }
        }, RoutingStrategies.Bubble, afterSelection);
        control.AddHandler(InputElement.PointerReleasedEvent, (_, _) => start = null, RoutingStrategies.Bubble, afterSelection);
        control.PointerMoved += async (_, e) =>
        {
            if (start is not { } from || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            {
                return;
            }

            var now = e.GetPosition(control);
            if (Math.Abs(now.X - from.X) + Math.Abs(now.Y - from.Y) < StartDistance || payload() is not { } text)
            {
                return;
            }

            start = null;
            var data = new DataObject();
            data.Set(format, text);
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
        };
    }

    public static void Target(Control control, Action<string, bool> dropped, Action<bool>? hover = null, string format = Format)
    {
        ArgumentNullException.ThrowIfNull(dropped);
        Target(control, (_, text, copy) => dropped(text, copy), hover, [format]);
    }

    public static void Target(Control control, Action<string, string, bool> dropped, Action<bool>? hover, IReadOnlyList<string> formats)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(dropped);
        ArgumentNullException.ThrowIfNull(formats);
        DragDrop.SetAllowDrop(control, true);
        control.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            var accepts = formats.Any(format => e.Data.Contains(format));
            e.DragEffects = accepts ? DragDropEffects.Move : DragDropEffects.None;
            hover?.Invoke(accepts);
            e.Handled = true;
        });
        control.AddHandler(DragDrop.DragLeaveEvent, (_, _) => hover?.Invoke(false));
        control.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            hover?.Invoke(false);
            foreach (var format in formats)
            {
                if (e.Data.Get(format) is string text)
                {
                    dropped(format, text, e.KeyModifiers.HasFlag(KeyModifiers.Control));
                    break;
                }
            }

            e.Handled = true;
        });
    }
}
