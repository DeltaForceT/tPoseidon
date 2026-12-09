using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace tPoseidon.Panel;

public static class PreviewDrag
{
    public const string Format = "tposeidon/shop-goods";
    public const double StartDistance = 6;

    public static void Source(Control control, Func<string?> payload)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(payload);
        Point? start = null;
        control.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            {
                start = e.GetPosition(control);
            }
        };
        control.PointerReleased += (_, _) => start = null;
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
            data.Set(Format, text);
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
        };
    }

    public static void Target(Control control, Action<string, bool> dropped, Action<bool>? hover = null)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(dropped);
        DragDrop.SetAllowDrop(control, true);
        control.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            var accepts = e.Data.Contains(Format);
            e.DragEffects = accepts ? DragDropEffects.Move : DragDropEffects.None;
            hover?.Invoke(accepts);
            e.Handled = true;
        });
        control.AddHandler(DragDrop.DragLeaveEvent, (_, _) => hover?.Invoke(false));
        control.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            hover?.Invoke(false);
            if (e.Data.Get(Format) is string text)
            {
                dropped(text, e.KeyModifiers.HasFlag(KeyModifiers.Control));
            }

            e.Handled = true;
        });
    }
}
