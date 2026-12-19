using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace tPoseidon.Panel;

public sealed class MapMusicView : StackPanel
{
    private readonly MapMusicModel _model;
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _current = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _original = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _changed = new() { Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.Warning };
    private readonly TextBlock _preview = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _packOff = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.Warning, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _noFiles = GmKit.Hint(Loc.T(Str.MapMusicNoFiles));
    private readonly TextBox _filter = GmKit.Box(Loc.T(Str.MapMusicFilter));
    private readonly ListBox _list = new() { Background = Tokens.Surface0, MaxHeight = 280, MinHeight = 120 };
    private readonly Button _use = GmKit.Plain(Loc.T(Str.MapMusicUse), primary: true);
    private readonly Button _silence = GmKit.Plain(Loc.T(Str.MapMusicSilence));
    private readonly Button _previewButton = GmKit.Plain(Loc.T(Str.MapMusicPreview));
    private readonly Button _stop = GmKit.Plain(Loc.T(Str.MapMusicStop));
    private readonly Button _reset = GmKit.Plain(Loc.T(Str.MapMusicReset));
    private readonly StackPanel _changes = new() { Spacing = 2 };
    private bool _filling;

    public MapMusicView(MapMusicModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 8;
        var changesCard = GmKit.Section(Loc.T(Str.MapMusicChangesHeading), null, _changes);
        Children.Add(_title);
        Children.Add(_current);
        Children.Add(_original);
        Children.Add(_changed);
        Children.Add(GmKit.Section(Loc.T(Str.MapMusicFilesHeading), null, _filter, _list, _noFiles, GmKit.Line(_use, _silence, _previewButton, _stop, _reset), _preview));
        Children.Add(_status);
        Children.Add(_error);
        Children.Add(_packOff);
        Children.Add(changesCard);
        Children.Add(GmKit.Hint(Loc.T(Str.MapMusicNote)));
        _filter.TextChanged += (_, _) =>
        {
            if (!_filling) _model.SetFilter(_filter.Text ?? string.Empty);
        };
        _list.SelectionChanged += (_, _) =>
        {
            if (!_filling) _model.Select(_list.SelectedItem as string);
        };
        _use.Click += async (_, _) => await _model.UseAsync().ConfigureAwait(true);
        _silence.Click += async (_, _) => await _model.SilenceAsync().ConfigureAwait(true);
        _reset.Click += async (_, _) => await _model.ResetAsync().ConfigureAwait(true);
        _previewButton.Click += (_, _) => _model.Preview();
        _stop.Click += (_, _) => _model.StopPreview();
        _model.Changed += OnChanged;
        DetachedFromVisualTree += (_, _) => _model.StopPreview();
        Refresh();
    }

    public MapMusicModel Model => _model;

    public ListBox FileList => _list;

    public TextBox FilterBox => _filter;

    public Button UseButton => _use;

    public Button SilenceButton => _silence;

    public Button PreviewButton => _previewButton;

    public Button StopButton => _stop;

    public Button ResetButton => _reset;

    public TextBlock TitleText => _title;

    public TextBlock CurrentText => _current;

    public TextBlock OriginalText => _original;

    public TextBlock StatusText => _status;

    public TextBlock ErrorText => _error;

    public TextBlock PreviewText => _preview;

    public TextBlock PackOffText => _packOff;

    public TextBlock NoFilesText => _noFiles;

    public StackPanel ChangeList => _changes;

    private void OnChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Refresh();
        }
        else
        {
            Dispatcher.UIThread.Post(Refresh);
        }
    }

    public void Refresh()
    {
        _filling = true;
        try
        {
            var shown = _model.Shown;
            if (!shown.SequenceEqual(_list.ItemsSource as IEnumerable<string> ?? []))
            {
                _list.ItemsSource = shown.ToList();
            }

            _list.SelectedItem = _model.Selected is { } selected && shown.Contains(selected) ? selected : null;
            _title.Text = _model.HasMap ? _model.MapTitle : Loc.T(Str.MapMusicNoMap);
            _current.IsVisible = _model.HasMap && _model.Loaded;
            _current.Text = Loc.F(Str.MapMusicCurrent, _model.CurrentText);
            _original.IsVisible = _current.IsVisible;
            _original.Text = Loc.F(Str.MapMusicOriginal, _model.OriginalText);
            _changed.IsVisible = _model.IsChanged;
            _changed.Text = Loc.T(Str.MapMusicChangedMark);
            _status.Text = _model.Busy ? Loc.T(Str.MapMusicLoading) : _model.ResultText;
            _error.Text = _model.LoadError.Length > 0 ? _model.LoadError : _model.ErrorText;
            _error.IsVisible = _error.Text.Length > 0;
            _preview.Text = _model.PreviewText;
            _packOff.Text = Loc.T(Str.MapMusicPackOff);
            _packOff.IsVisible = _model.PackOff;
            _noFiles.IsVisible = _model.FolderMissing;
            _use.IsEnabled = _model.CanUse;
            _silence.IsEnabled = !_model.Busy && _model.HasMap && _model.Loaded && _model.CanSilence;
            _previewButton.IsEnabled = _model.CanPreview;
            _stop.IsEnabled = _model.PreviewText.Length > 0;
            _reset.IsEnabled = _model.CanReset;
            RefreshChanges();
        }
        finally
        {
            _filling = false;
        }
    }

    private void RefreshChanges()
    {
        _changes.Children.Clear();
        var lines = _model.ChangeLines;
        if (lines.Count == 0)
        {
            _changes.Children.Add(GmKit.Hint(Loc.T(Str.MapMusicChangesNone)));
            return;
        }

        foreach (var line in lines)
        {
            _changes.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption });
        }
    }
}

public sealed class MapMusicWindow : GameWindow
{
    private readonly MapMusicView _view;

    public MapMusicWindow(MapMusicModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        _view = new MapMusicView(model);
        Title = Loc.T(Str.MapMusicWindow);
        Width = 640;
        Height = 760;
        MinWidth = 480;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Icon = PanelAssets.WindowIcon();
        Content = new ScrollViewer { Padding = new Thickness(12), Content = _view };
        Opened += async (_, _) =>
        {
            if (!model.Loaded) await model.LoadAsync().ConfigureAwait(true);
        };
        Closed += (_, _) => model.StopPreview();
    }

    public MapMusicView View => _view;
}
