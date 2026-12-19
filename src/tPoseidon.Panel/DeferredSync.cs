using Avalonia.Threading;

namespace tPoseidon.Panel;

internal sealed class DeferredSync(Action sync)
{
    [ThreadStatic]
    private static bool _active;

    private bool _clicking;
    private bool _dirty;

    public static bool Active => _active;

    public void Click(Action select)
    {
        _clicking = true;
        _active = true;
        try
        {
            select();
        }
        finally
        {
            _clicking = false;
            _active = false;
        }
    }

    public bool Defer()
    {
        if (!_clicking)
        {
            return false;
        }

        if (!_dirty)
        {
            _dirty = true;
            Dispatcher.UIThread.Post(Flush, DispatcherPriority.Background);
        }

        return true;
    }

    public void Ran() => _dirty = false;

    private void Flush()
    {
        if (_dirty)
        {
            sync();
        }
    }
}
