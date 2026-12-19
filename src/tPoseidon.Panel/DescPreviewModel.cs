using tPoseidon.Core.Translator.Preview;

namespace tPoseidon.Panel;

public enum DescPreviewState
{
    Idle,
    NoClient,
    Loading,
    Ready,
    Failed,
}

public sealed class DescPreviewModel
{
    private readonly IGameDataBackend _backend;
    private int _ticket;
    private object? _key;

    public DescPreviewModel(IGameDataBackend backend) => _backend = backend ?? throw new ArgumentNullException(nameof(backend));

    public event Action? Changed;

    public DescPreviewState State { get; private set; }

    public WindowPreview? Result { get; private set; }

    public string Failure { get; private set; } = string.Empty;

    public Task Pending { get; private set; } = Task.CompletedTask;

    public void Clear()
    {
        _ticket++;
        _key = null;
        State = DescPreviewState.Idle;
        Result = null;
        Failure = string.Empty;
        Changed?.Invoke();
    }

    public Task Show(Func<PreviewAssets, WindowPreview>? render, object? key = null)
    {
        if (render is null)
        {
            Clear();
            return Task.CompletedTask;
        }

        if (key is not null && Equals(key, _key) && State is DescPreviewState.Loading or DescPreviewState.Ready)
        {
            return Pending;
        }

        _key = key;
        var ticket = ++_ticket;
        State = DescPreviewState.Loading;
        Failure = string.Empty;
        Changed?.Invoke();
        Pending = Run(ticket, render);
        return Pending;
    }

    private async Task Run(int ticket, Func<PreviewAssets, WindowPreview> render)
    {
        try
        {
            var assets = await _backend.PreviewAssetsAsync().ConfigureAwait(false);
            if (ticket != _ticket)
            {
                return;
            }

            if (assets is null)
            {
                Finish(ticket, DescPreviewState.NoClient, null, string.Empty);
                return;
            }

            var drawn = await Task.Run(() => ticket == _ticket ? render(assets) : null).ConfigureAwait(false);
            Finish(ticket, DescPreviewState.Ready, drawn, string.Empty);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Finish(ticket, DescPreviewState.Failed, null, ex.Message);
        }
    }

    private void Finish(int ticket, DescPreviewState state, WindowPreview? result, string failure)
    {
        if (ticket != _ticket)
        {
            return;
        }

        State = state;
        Result = result ?? (state == DescPreviewState.Ready ? Result : null);
        Failure = failure;
        Changed?.Invoke();
    }
}
