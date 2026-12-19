using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapEdit;

namespace tPoseidon.Panel;

public sealed class MapNewMapPanel : Border
{
    private readonly MapEditorModel _model;
    private readonly ComboBox _base = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _id = GmKit.Box(string.Empty, 90);
    private readonly TextBox _name = GmKit.Box(string.Empty);
    private readonly TextBox _stem = GmKit.Box(string.Empty);
    private readonly ComboBox _musicChoice = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Control _musicField;
    private readonly List<string> _musicFiles = [];
    private MapMusicModel? _music;
    private readonly TextBlock _problems = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly Button _create = GmKit.Plain(Loc.T(MapStr.NewMapCreate), primary: true);
    private readonly Button _cancel = GmKit.Plain(Loc.T(MapStr.NewMapCancel));
    private readonly List<MapListEntry> _bases = [];
    private bool _stemEdited;
    private bool _filling;

    public MapNewMapPanel(MapEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Background = Tokens.Surface1;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(10, 8);
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = Loc.T(MapStr.NewMapHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        stack.Children.Add(GmKit.Field(Loc.T(MapStr.NewMapBase), _base));
        stack.Children.Add(GmKit.Field(Loc.T(MapStr.NewMapIdLabel), _id));
        stack.Children.Add(GmKit.Field(Loc.T(MapStr.NewMapNameLabel), _name));
        stack.Children.Add(GmKit.Field(Loc.T(MapStr.NewMapFileLabel), _stem));
        _musicField = GmKit.Field(Loc.T(Str.MapMusicNewMap), _musicChoice);
        _musicField.IsVisible = false;
        stack.Children.Add(_musicField);
        stack.Children.Add(_problems);
        stack.Children.Add(GmKit.Line(_create, _cancel));
        stack.Children.Add(GmKit.Hint(Loc.T(MapStr.NewMapNote)));
        Child = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        _base.SelectionChanged += (_, _) => OnBaseChanged();
        _id.TextChanged += (_, _) => Validate();
        _name.TextChanged += (_, _) => Validate();
        _stem.TextChanged += (_, _) =>
        {
            if (!_filling) _stemEdited = true;
            Validate();
        };
        _create.Click += async (_, _) => await CreateAsync().ConfigureAwait(true);
        _cancel.Click += (_, _) => Cancelled?.Invoke();
    }

    public event Action? Cancelled;

    public event Action<MapListEntry>? Created;

    public event Action<string>? MusicReported;

    public MapMusicModel? Music
    {
        get => _music;
        set
        {
            _music = value;
            _musicField.IsVisible = value is not null;
            FillMusic();
        }
    }

    public ComboBox MusicBox => _musicChoice;

    public string? ChosenMusic => _musicChoice.SelectedIndex > 0 && _musicChoice.SelectedIndex <= _musicFiles.Count ? _musicFiles[_musicChoice.SelectedIndex - 1] : null;

    public async Task LoadMusicAsync()
    {
        if (_music is { Loaded: false } music) await music.LoadAsync().ConfigureAwait(true);
        FillMusic();
    }

    private void FillMusic()
    {
        _musicFiles.Clear();
        if (_music is { } music) _musicFiles.AddRange(music.Files);
        _musicChoice.ItemsSource = new[] { Loc.T(Str.MapMusicNewMapNone) }.Concat(_musicFiles).ToList();
        _musicChoice.SelectedIndex = 0;
    }

    public TextBox IdBox => _id;

    public TextBox NameBox => _name;

    public TextBox StemBox => _stem;

    public ComboBox BaseBox => _base;

    public Button CreateButton => _create;

    public Button CancelButton => _cancel;

    public string ProblemText => _problems.Text ?? string.Empty;

    public void Open()
    {
        _bases.Clear();
        _bases.AddRange(_model.Source.Maps.Where(map => !map.IsNew));
        _base.ItemsSource = _bases.Select(map => map.Display).ToList();
        var current = _model.CurrentMap is { IsNew: false } open ? open : _bases.FirstOrDefault();
        _stemEdited = false;
        _base.SelectedIndex = current is null ? -1 : _bases.FindIndex(map => map.Id == current.Id);
        _id.Text = NewMapRules.NextFreeId(_model.Source)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _name.Text = string.Empty;
        OnBaseChanged();
        if (_music is not null) _ = LoadMusicAsync();
    }

    private MapListEntry? SelectedBase => _base.SelectedIndex >= 0 && _base.SelectedIndex < _bases.Count ? _bases[_base.SelectedIndex] : null;

    private void OnBaseChanged()
    {
        if (SelectedBase is { } baseMap && !_stemEdited)
        {
            _filling = true;
            _stem.Text = NewMapRules.SuggestStem(_model.Source, baseMap);
            _filling = false;
        }

        Validate();
    }

    private bool TryRequest(out MapListEntry baseMap, out int id)
    {
        baseMap = SelectedBase!;
        id = 0;
        return SelectedBase is not null && int.TryParse((_id.Text ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    private void Validate()
    {
        if (!TryRequest(out var baseMap, out var id))
        {
            _problems.Text = Loc.F(MapStr.NewMapIdRange, NewMapRules.FirstId, NewMapRules.LastId);
            _create.IsEnabled = false;
            return;
        }

        var problems = _model.CheckNewMap(baseMap, id, _name.Text ?? string.Empty, (_stem.Text ?? string.Empty).Trim());
        _problems.Text = string.Join(" ", problems.Select(problem => problem.Text));
        _create.IsEnabled = problems.Count == 0;
    }

    public async Task<MapListEntry?> CreateAsync()
    {
        if (!TryRequest(out var baseMap, out var id) || !_create.IsEnabled) return null;
        var music = ChosenMusic;
        var entry = await _model.CreateNewMapAsync(baseMap, id, _name.Text ?? string.Empty, (_stem.Text ?? string.Empty).Trim()).ConfigureAwait(true);
        if (entry is not null && music is not null && _music is { } model)
        {
            var done = await model.ApplyAsync(entry.Id, music).ConfigureAwait(true);
            MusicReported?.Invoke(done ? Loc.F(Str.MapMusicNewMapDone, music) : model.ErrorText);
        }

        if (entry is not null) Created?.Invoke(entry);
        return entry;
    }
}
