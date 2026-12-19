using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Input;
using tPoseidon.Core.Content;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed record MapSaveSettings(string ContentFolder, string Author, Func<ContentBase?> Base, Func<string, bool>? MapFileExists)
{
    public Func<TimeSpan, CancellationToken, Task<ContentReloadOutcomeFile?>>? Reload { get; init; }

    public Func<Task<string>>? Publish { get; init; }

    public TimeSpan ReloadTimeout { get; init; } = TimeSpan.FromSeconds(60);

    public string? ScriptsFolder { get; init; }

    public Action? ReloadScripts { get; init; }
}

public sealed class MapEditorWindow : GameWindow
{
    public const double LeftWidth = 272;
    public const double RightWidth = 350;
    public const double RightMinWidth = 280;
    public const double RightMaxWidth = 900;
    public const double NpcRightWidth = 560;
    public const double NpcLibraryHeight = 230;

    private readonly ContentControl _host = new();
    private readonly TextBlock _status = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Grid _rightGrid = new() { RowDefinitions = new RowDefinitions("Auto,5,*") };
    private readonly ContentControl _propertiesHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly ListBox _maps = new() { Background = Tokens.Surface0, Padding = new Thickness(0) };
    private readonly TextBox _mapFilter = GmKit.Box(Loc.T(MapStr.MapFilterPlaceholder));
    private readonly Dictionary<string, CheckBox> _toggles = [];
    private readonly StackPanel _layers = new() { Spacing = 1 };
    private readonly ColumnDefinition _rightColumn = new(RightWidth, GridUnitType.Pixel) { MinWidth = RightMinWidth, MaxWidth = RightMaxWidth };
    private readonly Dictionary<string, Button> _editButtons = [];
    private readonly Dictionary<EditTool, ToggleButton> _toolButtons = [];
    private readonly Func<Task<IMapDataSource>> _sourceFactory;
    private SwappableMapDataSource? _swappable;
    private bool _syncing;
    private bool _saving;
    private bool _catalogStale;
    private bool _refreshing;

    public MapEditorWindow(Func<Task<IMapDataSource>> sourceFactory)
    {
        ArgumentNullException.ThrowIfNull(sourceFactory);
        Title = Loc.T(MapStr.Title);
        Width = 1500;
        Height = 900;
        MinWidth = 1000;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = PanelAssets.WindowIcon();
        _startStatus = new LoadTracker(() => Loc.T(MapStr.Loading), () => Start(sourceFactory));
        _startOverlay.Bind(_startStatus);
        _host.Content = _startOverlay;
        Content = _host;
        _sourceFactory = sourceFactory;
        Ready = Start(sourceFactory);
        Closed += (_, _) =>
        {
            Canvas?.Detach();
            DropsWindow?.Close();
            MusicWindow?.Close();
            CatalogHub.Changed -= OnCatalogChanged;
        };
    }

    private readonly LoadOverlay _startOverlay = new() { Margin = new Thickness(20) };
    private readonly LoadTracker _startStatus;

    public Task Ready { get; }

    public LoadOverlay StartOverlay => _startOverlay;

    public ILoadStatus StartStatus => _startStatus;

    public MapEditorModel? Model { get; private set; }

    public MapCanvas? Canvas { get; private set; }

    public MapLibraryPanel? Library { get; private set; }

    public MapPropertiesPanel? Properties { get; private set; }

    public NpcPanel? NpcPanel { get; private set; }

    public MapNewMapPanel? NewMapPanel { get; private set; }

    public Button? NewMapButton { get; private set; }

    public NpcEditorHub? Hub { get; private set; }

    public ContentControl PropertiesHost => _propertiesHost;

    public ColumnDefinition RightColumn => _rightColumn;

    public ListBox Maps => _maps;

    public TextBox MapFilterBox => _mapFilter;

    public TextBlock Status => _status;

    public IReadOnlyDictionary<string, CheckBox> Toggles => _toggles;

    public StackPanel LayerList => _layers;

    public string? StartupError { get; private set; }

    public MapSaveSettings? SaveSettings
    {
        get => _saveSettings;
        set
        {
            _saveSettings = value;
            if (Model is { } current) current.SavedEditsFolder = value?.ContentFolder;
            Hub?.Configure(value?.ScriptsFolder is { Length: > 0 } scripts ? new NpcScriptStore(scripts) : null, value?.ReloadScripts);
        }
    }

    private MapSaveSettings? _saveSettings;

    public IReadOnlyDictionary<string, Button> EditButtons => _editButtons;

    public IReadOnlyDictionary<EditTool, ToggleButton> ToolButtons => _toolButtons;

    public PackSaveResult? LastSaveResult { get; private set; }

    public IDropsBackend? DropsBackend
    {
        get => _dropsBackend;
        set
        {
            _dropsBackend = value;
            RefreshEditButtons();
        }
    }

    private IDropsBackend? _dropsBackend;

    public MapMusicModel? Music
    {
        get => _music;
        set
        {
            _music = value;
            if (value is not null) value.MapName = id => Model?.Source.Maps.FirstOrDefault(map => map.Id == id)?.Name ?? string.Empty;
            if (NewMapPanel is { } panel) panel.Music = value;
            ShowMusicMap();
            RefreshEditButtons();
        }
    }

    private MapMusicModel? _music;

    public MapMusicWindow? MusicWindow { get; private set; }

    public MapMusicWindow? OpenMusic()
    {
        if (Music is not { } music)
        {
            return null;
        }

        if (MusicWindow is { } open)
        {
            ShowMusicMap();
            open.Activate();
            return open;
        }

        var window = new MapMusicWindow(music);
        MusicWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(MusicWindow, window)) MusicWindow = null;
            RefreshEditButtons();
        };
        ShowMusicMap();
        window.Show(this);
        RefreshEditButtons();
        return window;
    }

    private void ShowMusicMap()
    {
        if (Music is not { } music) return;
        if (Model?.CurrentMap is { } map) music.ShowMap(map.Id, map.Name.Length > 0 ? map.Name : map.Md3Name);
        else music.ShowMap(0, string.Empty);
    }

    public MapDropsWindow? DropsWindow { get; private set; }

    public MapDropsWindow? OpenDrops()
    {
        if (DropsBackend is not { } backend)
        {
            return null;
        }

        if (DropsWindow is { } open)
        {
            ShowDropsMap();
            open.Activate();
            return open;
        }

        var window = new MapDropsWindow(backend);
        DropsWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(DropsWindow, window)) DropsWindow = null;
            RefreshEditButtons();
        };
        ShowDropsMap();
        window.Show(this);
        RefreshEditButtons();
        return window;
    }

    private void ShowDropsMap()
    {
        if (DropsWindow is not { } window) return;
        if (Model?.CurrentMap is { } map) window.View.ShowMap(map.Id, map.Name);
        else window.View.ShowMap(0, string.Empty);
    }

    private async Task Start(Func<Task<IMapDataSource>> sourceFactory)
    {
        StartupError = null;
        try
        {
            var source = await sourceFactory().ConfigureAwait(true);
            _swappable = new SwappableMapDataSource(source);
            Attach(new MapEditorModel(_swappable));
            CatalogHub.Changed += OnCatalogChanged;
            _startStatus.Succeed();
        }
        catch (Exception ex) when (ex is MapLoadException or IOException or InvalidDataException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            StartupError = ex.Message;
            _host.Content = _startOverlay;
            _startStatus.Fail(ex.Message);
        }
    }

    private void Attach(MapEditorModel model)
    {
        Model = model;
        model.SavedEditsFolder = SaveSettings?.ContentFolder;
        Canvas = new MapCanvas(model);
        Library = new MapLibraryPanel(model);
        Properties = new MapPropertiesPanel(model);
        _propertiesHost.Content = Properties;
        Hub = new NpcEditorHub(model.Source, SaveSettings?.ScriptsFolder is { Length: > 0 } scripts ? new NpcScriptStore(scripts) : null, SaveSettings?.ReloadScripts);
        NpcPanel = new NpcPanel(model, Hub, Properties);
        NewMapPanel = new MapNewMapPanel(model) { Music = Music };
        NewMapPanel.Cancelled += CloseNewMap;
        NewMapPanel.Created += _ => CloseNewMap();
        NewMapPanel.MusicReported += text => _status.Text = text;
        model.MapsChanged += RefreshMapList;
        Hub.Changed += () => _status.Text = StatusText(model);
        model.SelectionChanged += ShowSelection;
        model.MapOpened += ShowSelection;
        model.StatusChanged += () => _status.Text = StatusText(model);
        _status.Text = StatusText(model);
        _maps.ItemsSource = model.FilteredMaps;
        _maps.ItemTemplate = new FuncDataTemplate<MapListEntry>((entry, _) => new TextBlock { Text = entry?.Display ?? string.Empty, Margin = new Thickness(6, 2), TextTrimming = TextTrimming.CharacterEllipsis }, false);
        _maps.SelectionChanged += async (_, _) =>
        {
            if (_syncing || _maps.SelectedItem is not MapListEntry entry) return;
            await model.OpenMapAsync(entry.Id).ConfigureAwait(true);
        };
        _mapFilter.TextChanged += (_, _) =>
        {
            model.SetMapFilter(_mapFilter.Text ?? string.Empty);
            _syncing = true;
            _maps.ItemsSource = model.FilteredMaps;
            _maps.SelectedItem = model.CurrentMap is { } current ? model.FilteredMaps.FirstOrDefault(map => map.Id == current.Id) : null;
            _syncing = false;
        };
        model.MapOpened += () =>
        {
            RebuildLayers();
            _syncing = true;
            _maps.SelectedItem = model.FilteredMaps.FirstOrDefault(map => map.Id == model.CurrentMap?.Id);
            if (_maps.SelectedItem is not null) _maps.ScrollIntoView(_maps.SelectedItem);
            _syncing = false;
            Title = Loc.T(MapStr.Title) + " - " + model.CurrentMap?.Display;
        };
        model.EditChanged += RefreshEditButtons;
        model.EditChanged += () =>
        {
            if (_catalogStale && model.UnappliedChanges == 0)
            {
                Dispatcher.UIThread.Post(() => _ = RefreshCatalogAsync(), DispatcherPriority.Background);
            }
        };
        model.MapOpened += RefreshEditButtons;
        model.MapOpened += ShowDropsMap;
        model.MapOpened += ShowMusicMap;
        AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _host.Content = BuildLayout(model);
        RefreshEditButtons();
    }

    public int CatalogRefreshes { get; private set; }

    public bool CatalogStale => _catalogStale;

    private void OnCatalogChanged(string source)
    {
        if (source == CatalogSources.MapEditor)
        {
            return;
        }

        Dispatcher.UIThread.Post(() => _ = RefreshCatalogAsync(), DispatcherPriority.Background);
    }

    public async Task RefreshCatalogAsync()
    {
        if (Model is not { } model || _swappable is not { } swappable || _refreshing)
        {
            return;
        }

        if (model.UnappliedChanges > 0)
        {
            _catalogStale = true;
            return;
        }

        _refreshing = true;
        try
        {
            var fresh = await _sourceFactory().ConfigureAwait(true);
            if (model.UnappliedChanges > 0)
            {
                _catalogStale = true;
                return;
            }

            swappable.Swap(fresh);
            _catalogStale = false;
            CatalogRefreshes++;
            model.RefreshCatalog();
        }
        catch (Exception ex) when (ex is MapLoadException or IOException or InvalidDataException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            _catalogStale = true;
        }
        finally
        {
            _refreshing = false;
        }
    }

    private string StatusText(MapEditorModel model)
    {
        var line = model.StatusLine();
        return Hub is { Unapplied: > 0 } hub ? line + " | " + Loc.F(MapStr.StatusScripts, hub.Unapplied) : line;
    }

    public bool NpcMode { get; private set; }

    private bool _selectionPending;

    private void ShowSelection()
    {
        if (_selectionPending) return;
        _selectionPending = true;
        Dispatcher.UIThread.Post(ApplySelection, DispatcherPriority.Background);
    }

    private void ApplySelection()
    {
        _selectionPending = false;
        if (Model is not { } model || NpcPanel is not { } panel || Properties is not { } properties) return;
        var npc = model.Selected is { Kind: MapObjectKind.Npc, Npc: not null } item ? item : null;
        if (npc is not null)
        {
            panel.Show(npc);
            if (!NpcMode)
            {
                _propertiesHost.Content = null;
                panel.AttachProperties();
            }

            _propertiesHost.Content = panel;
            _propertiesHost.MaxHeight = double.PositiveInfinity;
            _rightGrid.RowDefinitions[0].Height = GridLength.Star;
            _rightGrid.RowDefinitions[2].Height = new GridLength(NpcLibraryHeight);
            if (!NpcMode) _normalRightWidth = _rightColumn.Width;
            _rightColumn.Width = new GridLength(NpcRightWidth, GridUnitType.Pixel);
            NpcMode = true;
            return;
        }

        if (!NpcMode) return;
        _propertiesHost.Content = null;
        panel.DetachProperties();
        _propertiesHost.Content = properties;
        _propertiesHost.MaxHeight = 420;
        _rightGrid.RowDefinitions[0].Height = GridLength.Auto;
        _rightGrid.RowDefinitions[2].Height = GridLength.Star;
        _rightColumn.Width = _normalRightWidth;
        NpcMode = false;
    }

    private GridLength _normalRightWidth = new(RightWidth, GridUnitType.Pixel);

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (Model is not { } model || e.Handled) return;
        if (FocusManager?.GetFocusedElement() is TextBox) return;
        if (MapCanvas.Shortcut(model, e)) e.Handled = true;
    }

    private void RefreshEditButtons()
    {
        if (Model is not { } model) return;
        var session = model.Session;
        if (_editButtons.TryGetValue("undo", out var undo)) undo.IsEnabled = session?.CanUndo == true;
        if (_editButtons.TryGetValue("redo", out var redo)) redo.IsEnabled = session?.CanRedo == true;
        if (_editButtons.TryGetValue("delete", out var delete)) delete.IsEnabled = model.Selected is not null;
        if (_editButtons.TryGetValue("save", out var save)) save.IsEnabled = !_saving && model.UnappliedChanges > 0 && SaveSettings is not null;
        if (_editButtons.TryGetValue("apply", out var apply)) apply.IsEnabled = !_saving && SaveSettings?.Reload is not null && model.CurrentMap is not null;
        if (_editButtons.TryGetValue("publish", out var publish)) publish.IsEnabled = !_saving && SaveSettings?.Publish is not null;
        if (_editButtons.TryGetValue("drops", out var drops)) drops.IsEnabled = DropsBackend is not null && model.CurrentMap is not null;
        if (_editButtons.TryGetValue("music", out var music)) music.IsEnabled = Music is not null && model.CurrentMap is not null;
        foreach (var (tool, button) in _toolButtons) button.IsChecked = model.Tool == tool;
    }

    private async Task SaveAsync()
    {
        if (Model is not { } model || SaveSettings is not { } settings || _saving) return;
        _saving = true;
        RefreshEditButtons();
        try
        {
            var result = await model.SaveAsync(settings.ContentFolder, settings.Author, settings.Base, settings.MapFileExists).ConfigureAwait(true);
            LastSaveResult = result;
            _status.Text = result.PackFile is null ? Loc.T(MapStr.SaveNothing) : Loc.F(MapStr.SaveDone, Path.GetFileName(result.PackFile), result.Errors, result.Warnings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            _status.Text = Loc.F(MapStr.SaveFailed, ex.Message);
        }
        finally
        {
            _saving = false;
            RefreshEditButtons();
        }
    }

    public Task SaveNowAsync() => SaveAsync();

    public ApplyReport? LastApply { get; private set; }

    public string? LastPublish { get; private set; }

    private async Task ApplyAsync()
    {
        if (Model is not { } model || SaveSettings is not { Reload: { } reload } settings || _saving) return;
        _saving = true;
        RefreshEditButtons();
        try
        {
            var flow = new MapApplyFlow(
                async () =>
                {
                    var result = await model.SaveAsync(settings.ContentFolder, settings.Author, settings.Base, settings.MapFileExists).ConfigureAwait(true);
                    LastSaveResult = result;
                    return result;
                },
                reload,
                settings.ReloadTimeout,
                Hub is { HasStore: true } hub ? hub.ApplyAll : null);
            flow.Progress += report => Dispatcher.UIThread.Post(() => _status.Text = report.Text);
            LastApply = await flow.RunAsync(model.UnappliedChanges > 0, Hub?.Unapplied > 0).ConfigureAwait(true);
            _status.Text = LastApply.Text;
        }
        finally
        {
            _saving = false;
            RefreshEditButtons();
        }
    }

    private async Task PublishAsync()
    {
        if (SaveSettings is not { Publish: { } publish } || _saving) return;
        _saving = true;
        RefreshEditButtons();
        _status.Text = Loc.T(MapStr.PublishRunning);
        try
        {
            LastPublish = await publish().ConfigureAwait(true);
            _status.Text = LastPublish;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or tPoseidon.Hosting.HostingException)
        {
            LastPublish = Loc.F(MapStr.PublishFailed, ex.Message);
            _status.Text = LastPublish;
        }
        finally
        {
            _saving = false;
            RefreshEditButtons();
        }
    }

    public Task ApplyNowAsync() => ApplyAsync();

    public Task PublishNowAsync() => PublishAsync();

    private Grid BuildLayout(MapEditorModel model)
    {
        var left = BuildLeft(model);
        var centre = BuildCentre(model);
        var right = BuildRight();
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition(LeftWidth, GridUnitType.Pixel) { MinWidth = 200 });
        body.ColumnDefinitions.Add(new ColumnDefinition(5, GridUnitType.Pixel));
        body.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 300 });
        body.ColumnDefinitions.Add(new ColumnDefinition(5, GridUnitType.Pixel));
        body.ColumnDefinitions.Add(_rightColumn);
        body.Children.Add(left);
        var splitLeft = Splitter();
        Grid.SetColumn(splitLeft, 1);
        body.Children.Add(splitLeft);
        Grid.SetColumn(centre, 2);
        body.Children.Add(centre);
        var splitRight = Splitter();
        Grid.SetColumn(splitRight, 3);
        body.Children.Add(splitRight);
        Grid.SetColumn(right, 4);
        body.Children.Add(right);
        var bar = new Border { Background = Tokens.Surface2, Padding = new Thickness(10, 3), Child = _status, Height = 24 };
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(6, 0, 6, 0) };
        root.Children.Add(BuildEditBar(model));
        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Grid.SetRow(bar, 2);
        root.Children.Add(bar);
        return root;
    }

    private static GridSplitter Splitter()
    {
        var splitter = new GridSplitter { Background = Tokens.BorderSubtle, ResizeDirection = GridResizeDirection.Columns, HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(splitter, Loc.T(MapStr.SplitterHint));
        return splitter;
    }

    private Grid BuildLeft(MapEditorModel model)
    {
        var mapsHeading = new TextBlock { Text = Loc.T(MapStr.MapsHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption };
        var mapsGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), Margin = new Thickness(8) };
        var newMap = GmKit.Plain(Loc.T(MapStr.NewMapButton));
        ToolTip.SetTip(newMap, Loc.T(MapStr.NewMapTip));
        newMap.Click += (_, _) => OpenNewMap();
        NewMapButton = newMap;
        mapsGrid.Children.Add(GmKit.Line(mapsHeading, newMap));
        Grid.SetRow(_mapFilter, 1);
        _mapFilter.Margin = new Thickness(0, 4, 0, 4);
        mapsGrid.Children.Add(_mapFilter);
        Grid.SetRow(_maps, 2);
        mapsGrid.Children.Add(_maps);
        var maps = Card(mapsGrid);

        var view = new StackPanel { Spacing = 2, Margin = new Thickness(8) };
        view.Children.Add(new TextBlock { Text = Loc.T(MapStr.ViewHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        AddToggle(view, nameof(MapViewOptions.Grid), MapStr.ToggleGrid, model.Options.Grid, value => model.Options.Grid = value);
        AddToggle(view, nameof(MapViewOptions.Regions), MapStr.ToggleRegions, model.Options.Regions, value => model.Options.Regions = value);
        AddToggle(view, nameof(MapViewOptions.Spots), MapStr.ToggleSpots, model.Options.Spots, value => model.Options.Spots = value);
        AddToggle(view, nameof(MapViewOptions.Npcs), MapStr.ToggleNpcs, model.Options.Npcs, value => model.Options.Npcs = value);
        AddToggle(view, nameof(MapViewOptions.Spawns), MapStr.ToggleSpawns, model.Options.Spawns, value => model.Options.Spawns = value);
        AddToggle(view, nameof(MapViewOptions.Names), MapStr.ToggleNames, model.Options.Names, value => model.Options.Names = value);
        AddToggle(view, nameof(MapViewOptions.ThirdEye), MapStr.ToggleThirdEye, model.Options.ThirdEye, value => model.Options.ThirdEye = value);
        view.Children.Add(new TextBlock { Text = Loc.T(MapStr.LayersHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(0, 8, 0, 2) });
        view.Children.Add(new ScrollViewer { Content = _layers, MaxHeight = 190, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var viewCard = Card(new ScrollViewer { Content = view });

        var left = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        left.Children.Add(maps);
        Grid.SetRow(viewCard, 1);
        viewCard.Margin = new Thickness(0, 6, 0, 0);
        left.Children.Add(viewCard);
        return left;
    }

    private void AddToggle(Avalonia.Controls.Panel parent, string name, MapStr key, bool initial, Action<bool> apply)
    {
        var box = new CheckBox { Content = Loc.T(key), IsChecked = initial, Margin = new Thickness(0), MinHeight = 0, Padding = new Thickness(6, 0), FontSize = Tokens.FontSizeCaption };
        box.IsCheckedChanged += (_, _) => apply(box.IsChecked == true);
        _toggles[name] = box;
        parent.Children.Add(box);
    }

    public void OpenNewMap()
    {
        if (NewMapPanel is not { } panel) return;
        panel.Open();
        _propertiesHost.MaxHeight = 560;
        _propertiesHost.Content = panel;
    }

    private void CloseNewMap()
    {
        _propertiesHost.MaxHeight = 420;
        _propertiesHost.Content = Properties;
    }

    private void RefreshMapList()
    {
        if (Model is not { } model) return;
        _syncing = true;
        _maps.ItemsSource = model.FilteredMaps;
        _maps.SelectedItem = model.CurrentMap is { } current ? model.FilteredMaps.FirstOrDefault(map => map.Id == current.Id) : null;
        _syncing = false;
    }

    private void RebuildLayers()
    {
        _layers.Children.Clear();
        if (Model is not { } model) return;
        foreach (var layer in model.Layers)
        {
            var index = layer.Index;
            var box = new CheckBox { Content = layer.Line, IsChecked = layer.Visible, MinHeight = 0, Padding = new Thickness(6, 0), FontSize = Tokens.FontSizeCaption };
            box.IsCheckedChanged += (_, _) => model.SetLayerVisible(index, box.IsChecked == true);
            _layers.Children.Add(box);
        }
    }

    private Border BuildCentre(MapEditorModel model)
    {
        var canvas = Canvas!;
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8) };
        tools.Children.Add(ToolButton(Loc.T(MapStr.FitToView), model.FitToView));
        tools.Children.Add(ToolButton(Loc.T(MapStr.ActualSize), model.ActualSize));
        tools.Children.Add(ToolButton("+", () => model.ZoomBy(ViewTransform.ZoomStep, canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), Loc.T(MapStr.ZoomIn)));
        tools.Children.Add(ToolButton("-", () => model.ZoomBy(1 / ViewTransform.ZoomStep, canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), Loc.T(MapStr.ZoomOut)));
        var grid = new Grid();
        grid.Children.Add(canvas);
        grid.Children.Add(tools);
        return new Border { Child = grid, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), ClipToBounds = true };
    }

    private WrapPanel BuildEditBar(MapEditorModel model)
    {
        var bar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 2) };
        AddTool(bar, model, EditTool.Select, MapStr.ToolSelect);
        AddTool(bar, model, EditTool.Block, MapStr.ToolBlock);
        AddTool(bar, model, EditTool.Free, MapStr.ToolFree);
        AddTool(bar, model, EditTool.Tile, MapStr.ToolTile);
        AddTool(bar, model, EditTool.PickTile, MapStr.ToolPickTile);
        AddEdit(bar, "undo", MapStr.ToolUndo, () => model.Undo());
        AddEdit(bar, "redo", MapStr.ToolRedo, () => model.Redo());
        AddEdit(bar, "delete", MapStr.ToolDelete, () => model.DeleteSelected());
        AddEdit(bar, "save", MapStr.ToolSave, () => _ = SaveAsync(), MapStr.ToolSaveTip);
        AddEdit(bar, "apply", MapStr.ToolApply, () => _ = ApplyAsync(), MapStr.ToolApplyTip);
        AddEdit(bar, "publish", MapStr.ToolPublish, () => _ = PublishAsync(), MapStr.ToolPublishTip);
        var drops = GmKit.Plain(Loc.T(Str.DropsMapButton));
        drops.Margin = new Thickness(0, 2, 4, 2);
        drops.Click += (_, _) => OpenDrops();
        ToolTip.SetTip(drops, Loc.T(Str.DropsMapButtonTip));
        _editButtons["drops"] = drops;
        bar.Children.Add(drops);
        var musicButton = GmKit.Plain(Loc.T(Str.MapMusicButton));
        musicButton.Margin = new Thickness(0, 2, 4, 2);
        musicButton.Click += (_, _) => OpenMusic();
        ToolTip.SetTip(musicButton, Loc.T(Str.MapMusicButtonTip));
        _editButtons["music"] = musicButton;
        bar.Children.Add(musicButton);
        return bar;
    }

    private void AddTool(WrapPanel bar, MapEditorModel model, EditTool tool, MapStr text)
    {
        var button = new ToggleButton { Content = Loc.T(text), Margin = new Thickness(0, 2, 4, 2), Padding = new Thickness(10, 3), MinHeight = 0, FontSize = Tokens.FontSizeCaption };
        button.Click += (_, _) => model.SetTool(tool);
        _toolButtons[tool] = button;
        bar.Children.Add(button);
    }

    private void AddEdit(WrapPanel bar, string name, MapStr text, Action click, MapStr? tip = null)
    {
        var button = GmKit.Plain(Loc.T(text));
        button.Margin = new Thickness(0, 2, 4, 2);
        button.Click += (_, _) => click();
        if (tip is { } tipKey) ToolTip.SetTip(button, Loc.T(tipKey));
        _editButtons[name] = button;
        bar.Children.Add(button);
    }

    private static Button ToolButton(string text, Action click, string? tip = null)
    {
        var button = GmKit.Plain(text);
        button.Click += (_, _) => click();
        if (tip is not null) ToolTip.SetTip(button, tip);
        return button;
    }

    private Grid BuildRight()
    {
        var grid = _rightGrid;
        _propertiesHost.MinHeight = 120;
        _propertiesHost.MaxHeight = 420;
        grid.Children.Add(_propertiesHost);
        var split = new GridSplitter { Background = Tokens.BorderSubtle, ResizeDirection = GridResizeDirection.Rows, VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
        Grid.SetRow(split, 1);
        grid.Children.Add(split);
        Grid.SetRow(Library!, 2);
        grid.Children.Add(Library!);
        return grid;
    }

    private static Border Card(Control child) => new()
    {
        Background = Tokens.Surface1,
        BorderBrush = Tokens.BorderSubtle,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Child = child,
    };
}
