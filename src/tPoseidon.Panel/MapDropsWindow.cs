using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.Common;

namespace tPoseidon.Panel;

public sealed class MapDropsView : StackPanel
{
    private readonly DropsModel _model;
    private readonly DropEditorView _editor;
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly LoadOverlay _loading = new();
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly RadioButton _digging = new() { Content = Loc.T(Str.DropsDigging), GroupName = "map-drops" };
    private readonly RadioButton _monsters = new() { Content = Loc.T(Str.DropsEveryMonster), GroupName = "map-drops" };
    private readonly TextBlock _noDigging = GmKit.Hint(Loc.T(Str.DropsNoDigging));
    private readonly TextBlock _singleMonsters = GmKit.Hint(Loc.T(Str.DropsMapSingleMonsters));
    private readonly Border _choices;
    private bool _filling;
    private int _map;

    public MapDropsView(DropsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _editor = new DropEditorView(model);
        Spacing = 10;
        _choices = GmKit.Section(Loc.T(Str.DropsMapSource), null, GmKit.Line(_digging, _monsters), _noDigging, _singleMonsters);
        _loading.Bind(LoadStatuses.Drops(model));
        Children.Add(_title);
        Children.Add(_loading);
        Children.Add(_note);
        Children.Add(_choices);
        Children.Add(_editor);
        _digging.IsCheckedChanged += (_, _) =>
        {
            if (!_filling && _digging.IsChecked == true) _model.ChooseSource(ZoneDropSource.Drilling);
        };
        _monsters.IsCheckedChanged += (_, _) =>
        {
            if (!_filling && _monsters.IsChecked == true) _model.ChooseSource(ZoneDropSource.Monsters);
        };
        _model.Changed += Refresh;
        Refresh();
    }

    public DropsModel Model => _model;

    public DropEditorView Editor => _editor;

    public RadioButton DiggingChoice => _digging;

    public RadioButton MonstersChoice => _monsters;

    public TextBlock Note => _note;

    public LoadOverlay Loading => _loading;

    public TextBlock Title => _title;

    public void ShowMap(int map, string name)
    {
        _map = map;
        _title.Text = Loc.F(Str.DropsMapTitle, name, map);
        _model.ShowZone(map);
    }

    public void Refresh()
    {
        _filling = true;
        try
        {
            var ready = _model.Data is not null;
            var known = _model.Map is not null;
            _note.IsVisible = ready && !known;
            _note.Text = _map == 0 ? Loc.T(Str.DropsMapNone) : Loc.T(Str.DropsMapUnknown);
            _choices.IsVisible = ready && known;
            _editor.IsVisible = ready && known;
            var digging = _model.Source == ZoneDropSource.Drilling;
            _digging.IsEnabled = _model.CanDig;
            _noDigging.IsVisible = !_model.CanDig;
            _digging.IsChecked = digging;
            _monsters.IsChecked = !digging;
            _singleMonsters.IsVisible = !digging;
        }
        finally
        {
            _filling = false;
        }
    }
}

public sealed class MapDropsWindow : GameWindow
{
    private readonly MapDropsView _view;

    public MapDropsWindow(IDropsBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);
        var model = new DropsModel(backend);
        _view = new MapDropsView(model);
        Title = Loc.T(Str.DropsMapWindow);
        Width = 860;
        Height = 820;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Icon = PanelAssets.WindowIcon();
        Content = new ScrollViewer { Padding = new Thickness(12), Content = _view };
        Opened += async (_, _) => await model.LoadAsync().ConfigureAwait(true);
    }

    public MapDropsView View => _view;

    public Task LoadAsync() => _view.Model.LoadAsync();
}
