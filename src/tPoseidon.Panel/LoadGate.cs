using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace tPoseidon.Panel;

public enum LoadPhase
{
    Loading,
    Ready,
    Failed,
}

public interface ILoadStatus
{
    event Action? Changed;

    LoadPhase Phase { get; }

    string Message { get; }

    Task RetryAsync();
}

public sealed class LoadTracker : ILoadStatus
{
    private readonly Func<string> _loadingText;
    private readonly Func<Task> _retry;
    private LoadPhase _phase = LoadPhase.Loading;
    private string _error = string.Empty;

    public LoadTracker(Func<string> loadingText, Func<Task> retry)
    {
        _loadingText = loadingText ?? throw new ArgumentNullException(nameof(loadingText));
        _retry = retry ?? throw new ArgumentNullException(nameof(retry));
    }

    public event Action? Changed;

    public LoadPhase Phase => _phase;

    public string Message => _phase == LoadPhase.Failed ? _error : _loadingText();

    public void Begin() => Set(LoadPhase.Loading, string.Empty);

    public void Succeed() => Set(LoadPhase.Ready, string.Empty);

    public void Fail(string error) => Set(LoadPhase.Failed, string.IsNullOrWhiteSpace(error) ? Loc.T(Str.LoadGateFailedGeneric) : error);

    public void Finish(bool ok, string error)
    {
        if (ok)
        {
            Succeed();
        }
        else
        {
            Fail(error);
        }
    }

    public Task RetryAsync()
    {
        Begin();
        return _retry();
    }

    private void Set(LoadPhase phase, string error)
    {
        _phase = phase;
        _error = error;
        Changed?.Invoke();
    }
}

public sealed class DerivedLoadStatus : ILoadStatus
{
    private readonly Func<LoadPhase> _phase;
    private readonly Func<string> _message;
    private readonly Func<Task> _retry;
    private bool _retrying;

    public DerivedLoadStatus(Func<LoadPhase> phase, Func<string> message, Func<Task> retry, Action<Action> subscribe)
    {
        _phase = phase ?? throw new ArgumentNullException(nameof(phase));
        _message = message ?? throw new ArgumentNullException(nameof(message));
        _retry = retry ?? throw new ArgumentNullException(nameof(retry));
        ArgumentNullException.ThrowIfNull(subscribe);
        subscribe(() => Changed?.Invoke());
    }

    public event Action? Changed;

    public LoadPhase Phase => _retrying ? LoadPhase.Loading : _phase();

    public string Message => _message();

    public async Task RetryAsync()
    {
        _retrying = true;
        Changed?.Invoke();
        try
        {
            await _retry().ConfigureAwait(true);
        }
        finally
        {
            _retrying = false;
            Changed?.Invoke();
        }
    }
}

public static class LoadStatuses
{
    public static ILoadStatus Shops(ShopsModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new DerivedLoadStatus(
            () => model.IsLoaded ? LoadPhase.Ready : model.HasProblem ? LoadPhase.Failed : LoadPhase.Loading,
            () => model.IsLoaded || !model.HasProblem ? Loc.T(Str.LoadGateShops) : model.Problem,
            model.EnsureLoadedAsync,
            handler => model.Changed += handler);
    }

    public static ILoadStatus MyShop(MyShopModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new DerivedLoadStatus(
            () => model.Reading ? LoadPhase.Loading : !model.GoodsLoaded && model.ReadProblem.Length > 0 ? LoadPhase.Failed : LoadPhase.Ready,
            () => model.Reading || model.ReadProblem.Length == 0 ? Loc.T(Str.LoadGateMyShop) : model.ReadProblem,
            model.LoadAsync,
            handler => model.Changed += handler);
    }

    public static ILoadStatus Drops(DropsModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new DerivedLoadStatus(
            () => model.Data is not null ? LoadPhase.Ready : model.Problem.Length > 0 ? LoadPhase.Failed : LoadPhase.Loading,
            () => model.Data is null && model.Problem.Length > 0 ? model.Problem : Loc.T(Str.DropsLoading),
            model.LoadAsync,
            handler => model.Changed += handler);
    }

    public static ILoadStatus Transfer(GameDataTransferModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new DerivedLoadStatus(
            () => model.Reading ? LoadPhase.Loading : LoadPhase.Ready,
            () => Loc.T(Str.LoadGateTransfer),
            () => Task.CompletedTask,
            handler => model.Changed += handler);
    }
}

public sealed class LoadStatusGroup : ILoadStatus
{
    private readonly ILoadStatus[] _sources;

    public LoadStatusGroup(params ILoadStatus[] sources)
    {
        _sources = sources ?? throw new ArgumentNullException(nameof(sources));
        foreach (var source in _sources)
        {
            source.Changed += () => Changed?.Invoke();
        }
    }

    public event Action? Changed;

    public LoadPhase Phase =>
        _sources.Any(source => source.Phase == LoadPhase.Failed) ? LoadPhase.Failed :
        _sources.Any(source => source.Phase == LoadPhase.Loading) ? LoadPhase.Loading :
        LoadPhase.Ready;

    public string Message => (_sources.FirstOrDefault(source => source.Phase == Phase) ?? _sources[0]).Message;

    public Task RetryAsync() => (_sources.FirstOrDefault(source => source.Phase == LoadPhase.Failed) ?? _sources[0]).RetryAsync();
}

public sealed class LoadOverlay : Border
{
    private static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(180);

    private readonly ProgressBar _bar = new() { Height = 6, MinHeight = 0, MinWidth = 240, Foreground = Tokens.Accent, Background = Tokens.Surface2, CornerRadius = new CornerRadius(3), IsIndeterminate = true };
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _reason = new() { Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly Banner _error = new();
    private readonly Button _retry = PageParts.Action(Loc.T(Str.LoadGateRetry), primary: true);
    private readonly StackPanel _box = new() { Spacing = 10, MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Control> _targets = [];
    private ILoadStatus? _status;
    private bool _pendingShow;
    private bool _settled;

    public LoadOverlay()
    {
        MinHeight = 150;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        IsVisible = false;
        _box.Children.Add(_title);
        _box.Children.Add(_bar);
        _box.Children.Add(_reason);
        _box.Children.Add(_error);
        _retry.HorizontalAlignment = HorizontalAlignment.Center;
        _box.Children.Add(_retry);
        Child = _box;
        _retry.Click += async (_, _) =>
        {
            if (_status is { } status)
            {
                await status.RetryAsync().ConfigureAwait(true);
            }
        };
    }

    public ILoadStatus? Status => _status;

    public ProgressBar Bar => _bar;

    public TextBlock Title => _title;

    public TextBlock Reason => _reason;

    public Banner ErrorBanner => _error;

    public Button RetryButton => _retry;

    public bool Shown => IsVisible;

    public bool UseGrace { get; set; }

    public void Guard(params Control[] targets)
    {
        _targets.Clear();
        _targets.AddRange(targets);
        Apply();
    }

    public void Bind(ILoadStatus? status)
    {
        if (ReferenceEquals(_status, status))
        {
            Update();
            return;
        }

        if (_status is not null)
        {
            _status.Changed -= OnChanged;
        }

        _status = status;
        _settled = false;
        if (_status is not null)
        {
            _status.Changed += OnChanged;
        }

        Update();
    }

    public void Update()
    {
        var phase = _status?.Phase ?? LoadPhase.Ready;
        if (phase == LoadPhase.Ready)
        {
            _settled = true;
            _pendingShow = false;
            IsVisible = false;
            Apply();
            return;
        }

        var message = _status!.Message;
        var failed = phase == LoadPhase.Failed;
        _bar.IsVisible = !failed;
        _bar.IsIndeterminate = !failed && !Motion.Shared.Reduced;
        if (!failed && Motion.Shared.Reduced)
        {
            _bar.Minimum = 0;
            _bar.Maximum = 1;
            _bar.Value = 0.4;
        }

        _title.IsVisible = !failed;
        _title.Text = failed ? string.Empty : message;
        _reason.Text = failed ? Loc.T(Str.LoadGateFailedReason) : Loc.T(Str.LoadGateReason);
        _retry.IsVisible = failed;
        if (failed)
        {
            _error.Show(BannerKind.Error, Loc.T(Str.LoadGateFailedTitle), message);
        }
        else
        {
            _error.Hide();
        }

        var tint = Tokens.Surface0 is ISolidColorBrush solid ? solid.Color : Colors.Black;
        Background = new SolidColorBrush(tint, 0.93);
        if (UseGrace && _settled && !failed)
        {
            if (!_pendingShow)
            {
                _pendingShow = true;
                DispatcherTimer.RunOnce(() =>
                {
                    if (_pendingShow && _status is { Phase: LoadPhase.Loading })
                    {
                        IsVisible = true;
                        Apply();
                    }
                }, Grace);
            }

            return;
        }

        _pendingShow = false;
        IsVisible = true;
        Apply();
    }

    private void OnChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Update();
        }
        else
        {
            Dispatcher.UIThread.Post(Update);
        }
    }

    private void Apply()
    {
        foreach (var target in _targets)
        {
            target.IsEnabled = !IsVisible;
        }
    }
}

public sealed class LoadGate : Grid
{
    private readonly LoadOverlay _overlay = new();

    public LoadGate(Control content, ILoadStatus? status = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        Content = content;
        Children.Add(content);
        Children.Add(_overlay);
        _overlay.Guard(content);
        _overlay.Bind(status);
    }

    public Control Content { get; }

    public LoadOverlay Overlay => _overlay;

    public void Bind(ILoadStatus? status) => _overlay.Bind(status);
}
