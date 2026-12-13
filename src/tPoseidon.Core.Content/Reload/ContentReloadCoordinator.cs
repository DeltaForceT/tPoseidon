namespace tPoseidon.Core.Content;

public sealed class ContentReloadCoordinator(ContentReloader reloader, Action<string, ContentReloadResult> publish, Action<string>? log = null)
{
    private readonly object _gate = new();
    private readonly Queue<(string RequestId, TaskCompletionSource<ContentReloadResult> Done)> _queue = new();
    private Task<PreparedContentReload>? _running;
    private (string RequestId, TaskCompletionSource<ContentReloadResult> Done)? _active;

    public bool Busy
    {
        get
        {
            lock (_gate) return _running is not null || _queue.Count > 0;
        }
    }

    public Task<ContentReloadResult> Request(string requestId)
    {
        ArgumentException.ThrowIfNullOrEmpty(requestId);
        var done = new TaskCompletionSource<ContentReloadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) _queue.Enqueue((requestId, done));
        return done.Task;
    }

    public void Pump()
    {
        Task<PreparedContentReload>? finished = null;
        (string RequestId, TaskCompletionSource<ContentReloadResult> Done)? active = null;
        lock (_gate)
        {
            if (_running is { IsCompleted: true } completed)
            {
                finished = completed;
                active = _active;
                _running = null;
                _active = null;
            }
            else if (_running is null && _queue.Count > 0)
            {
                _active = _queue.Dequeue();
                _running = Task.Run(reloader.Prepare);
            }
        }

        if (finished is null || active is not { } request) return;
        ContentReloadResult result;
        try
        {
            result = reloader.Commit(finished.GetAwaiter().GetResult());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var text = ContentMessages.Text(ContentMessages.ReloadFailed, [ex.GetType().Name + ": " + ex.Message]);
            log?.Invoke(text);
            result = new ContentReloadResult(ContentReloadState.Failed, 0, 0, [], new ContentWorldOutcome(0, 0, 0), [text], reloader.Current.Fingerprint, DateTimeOffset.UtcNow);
        }

        publish(request.RequestId, result);
        request.Done.SetResult(result);
    }
}
