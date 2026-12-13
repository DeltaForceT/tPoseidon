using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.ClientArt.Outfits;

namespace tPoseidon.Panel;

public sealed class FashionPage : StackPanel
{
    private static readonly OutfitAction[] Actions = [OutfitAction.Stand, OutfitAction.Walk, OutfitAction.Run, OutfitAction.Sit, OutfitAction.Glad];

    private readonly FashionModel _model;
    private readonly Window _owner;
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly Grid _room = new() { ColumnDefinitions = new ColumnDefinitions("Auto,12,*") };
    private readonly ComboBox _wearer = Picker(226);
    private readonly ComboBox _species = Picker(110);
    private readonly ComboBox _tier = Picker(110);
    private readonly ComboBox _action = GmKit.Choice([Loc.T(Str.FashionStand), Loc.T(Str.FashionWalk), Loc.T(Str.FashionRun), Loc.T(Str.FashionSit), Loc.T(Str.FashionGlad)], 120);
    private readonly Button _left = GmKit.Plain("⟲");
    private readonly Button _right = GmKit.Plain("⟳");
    private readonly Button _hairBack = GmKit.Plain("‹");
    private readonly Button _hairNext = GmKit.Plain("›");
    private readonly TextBlock _hair = new() { VerticalAlignment = VerticalAlignment.Center, Width = 84, TextAlignment = TextAlignment.Center, FontSize = Tokens.FontSizeCaption };
    private readonly Button _random = GmKit.Plain(Loc.T(Str.FashionRandomOutfit));
    private readonly TextBox _name = GmKit.Box(string.Empty, 220);
    private readonly TextBox _level = GmKit.Box(string.Empty, 60);
    private readonly TextBox _price = GmKit.Box(string.Empty, 100);
    private readonly Button _save = GmKit.Plain(Loc.T(Str.FashionSave), primary: true);
    private readonly Button _saveNew = GmKit.Plain(Loc.T(Str.FashionSaveAsNew));
    private readonly Button _takeOff = GmKit.Plain(Loc.T(Str.FashionTakeOff));
    private readonly Button _remove = GmKit.Plain(Loc.T(Str.FashionRemove));
    private readonly CheckBox _everyJob = new() { Content = Loc.T(Str.FashionEveryJob) };
    private readonly Button _wear = GmKit.Plain(Loc.T(Str.FashionWearItNow), primary: true);
    private readonly Button _publish = GmKit.Plain(Loc.T(Str.FashionPublish));
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly Border _saleSection;
    private bool _filling;
    private bool _queued;
    private bool _sellersAsked;

    public FashionPage(FashionModel model, Window owner)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        Spacing = 10;
        Stage = new FashionStage(model);
        Wardrobe = new FashionWardrobeView(model);
        Drawing = new FashionDrawView(model);
        Colors = new FashionColorsView(model, Stage);
        Sale = new FashionSaleView(model);
        Children.Add(_note);
        var left = new StackPanel { Spacing = 8, Width = FashionStage.ShownWidth * Stage.Zoom + 2, VerticalAlignment = VerticalAlignment.Top };
        left.Children.Add(Stage);
        left.Children.Add(GmKit.Line(_left, _right, _action, _random));
        left.Children.Add(GmKit.Line(GmKit.Field(Loc.T(Str.FashionYourCharacter), _wearer)));
        var hair = new StackPanel { Orientation = Orientation.Horizontal, Children = { _hairBack, _hair, _hairNext } };
        left.Children.Add(GmKit.Line(GmKit.Field(Loc.T(Str.FashionAnimal), _species), GmKit.Field(Loc.T(Str.FashionJob), _tier), GmKit.Field(Loc.T(Str.FashionHair), hair)));
        _room.Children.Add(left);
        var right = new StackPanel { Spacing = 10 };
        right.Children.Add(GmKit.Section(Loc.T(Str.FashionWardrobe), Loc.T(Str.FashionWardrobeNote), Wardrobe));
        right.Children.Add(GmKit.Section(Loc.T(Str.FashionDrawTitle), Loc.T(Str.FashionDrawIntro), Drawing));
        right.Children.Add(GmKit.Section(Loc.T(Str.FashionColors), null, Colors));
        Grid.SetColumn(right, 2);
        _room.Children.Add(right);
        Children.Add(_room);
        DetailSection = GmKit.Section(
            Loc.T(Str.FashionThePiece),
            Loc.T(Str.FashionThePieceNote),
            GmKit.Line(GmKit.Field(Loc.T(Str.FashionName), _name), GmKit.Field(Loc.T(Str.FashionLevel), _level), GmKit.Field(Loc.T(Str.FashionPrice), _price), _save, _saveNew, _takeOff, _remove),
            _everyJob,
            GmKit.Line(_wear, _publish),
            _status);
        Children.Add(DetailSection);
        _saleSection = GmKit.Section(Loc.T(Str.FashionWhereToGetIt), null, Sale);
        Children.Add(_saleSection);
        Wire();
        _model.Changed += Queue;
        Refresh();
    }

    public event Action<FashionDrawWindow>? DrawingOpened;

    public FashionModel Model => _model;

    public FashionStage Stage { get; }

    public FashionWardrobeView Wardrobe { get; }

    public FashionDrawView Drawing { get; }

    public FashionColorsView Colors { get; }

    public FashionSaleView Sale { get; }

    public Border DetailSection { get; }

    public TextBlock Note => _note;

    public TextBlock Status => _status;

    public TextBox NameBox => _name;

    public TextBox LevelBox => _level;

    public TextBox PriceBox => _price;

    public CheckBox EveryJobBox => _everyJob;

    public Button SaveButton => _save;

    public Button RemoveButton => _remove;

    public Button WearButton => _wear;

    public Button TurnRight => _right;

    public ComboBox SpeciesBox => _species;

    public void Refresh()
    {
        _filling = true;
        try
        {
            var ready = _model.Data is not null;
            _note.IsVisible = !ready;
            _note.Text = _model.Problem.Length > 0 ? _model.Problem : Loc.T(Str.FashionLoading);
            _room.IsVisible = DetailSection.IsVisible = _saleSection.IsVisible = ready;
            if (!ready) return;
            Fill(_wearer, _model.Characters.Select(character => new Choice<FashionCharacter>(character, character.Display)), choice => choice == _model.Wearer);
            _wearer.PlaceholderText = Loc.T(Str.FashionNoCharacters);
            Fill(_species, _model.Species().Select(entry => new Choice<int>(entry.CharacterType, entry.Name)), species => species == OutfitRules.SpeciesOf(_model.CharacterType));
            Fill(_tier, _model.Tiers().Select(tier => new Choice<int>(tier, Loc.F(Str.FashionJobNumber, tier.ToString(CultureInfo.InvariantCulture)))), tier => tier == OutfitRules.TierOf(_model.CharacterType));
            _action.SelectedIndex = Array.IndexOf(Actions, _model.Action);
            _hair.Text = Loc.F(Str.FashionHairNumber, (_model.Hair + 1).ToString(CultureInfo.InvariantCulture));
            Wardrobe.Refresh();
            Drawing.Refresh();
            Colors.Refresh();
            Sale.Refresh();
            var piece = _model.Selected;
            foreach (var box in new[] { _name, _level, _price }) box.IsEnabled = piece is not null;
            if (!_name.IsFocused) _name.Text = piece?.Name ?? string.Empty;
            if (!_level.IsFocused) _level.Text = piece?.Level.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            if (!_price.IsFocused) _price.Text = piece?.Price.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            _everyJob.IsVisible = _model.CanBeForEveryJob;
            _everyJob.IsChecked = _model.ForEveryJob;
            _everyJob.IsEnabled = !_model.NeedsEveryJob;
            _save.IsEnabled = !_model.Busy && _model.HasUnsaved;
            _saveNew.IsEnabled = !_model.Busy && piece is { IsNew: false };
            _takeOff.IsEnabled = piece is not null;
            _remove.IsEnabled = !_model.Busy && piece is { IsNew: false };
            _wear.IsEnabled = !_model.Busy;
            _publish.IsVisible = _model.CanPublish;
            _publish.IsEnabled = !_model.Busy && _model.Mine.Count > 0;
            _status.Text = _model.Status;
            _status.Foreground = _model.StatusIsProblem ? Tokens.Warning : Tokens.TextSecondary;
        }
        finally
        {
            _filling = false;
        }
    }

    private static ComboBox Picker(double width) => new() { Height = 22, MinHeight = 0, Width = width, FontSize = Tokens.FontSizeBody, VerticalContentAlignment = VerticalAlignment.Center };

    private static void Fill<T>(ComboBox box, IEnumerable<Choice<T>> choices, Func<T, bool> chosen)
    {
        var list = choices.ToList();
        if (box.ItemsSource is not List<Choice<T>> shown || !shown.SequenceEqual(list)) box.ItemsSource = list;
        box.SelectedIndex = list.FindIndex(choice => chosen(choice.Value));
    }

    private void Wire()
    {
        _wearer.SelectionChanged += (_, _) => Chosen<FashionCharacter>(_wearer, _model.ChooseWearer);
        _species.SelectionChanged += (_, _) => Chosen<int>(_species, _model.ChooseSpecies);
        _tier.SelectionChanged += (_, _) => Chosen<int>(_tier, _model.ChooseTier);
        _action.SelectionChanged += (_, _) =>
        {
            if (!_filling && _action.SelectedIndex >= 0) _model.ChooseAction(Actions[_action.SelectedIndex]);
        };
        _left.Click += (_, _) => _model.Turn(1);
        _right.Click += (_, _) => _model.Turn(-1);
        _hairBack.Click += (_, _) => _model.ChooseHair(_model.Hair - 1);
        _hairNext.Click += (_, _) => _model.ChooseHair(_model.Hair + 1);
        _random.Click += (_, _) => _model.RandomOutfit();
        foreach (var box in new[] { _name, _level, _price }) box.TextChanged += (_, _) => Describe();
        _save.Click += async (_, _) =>
        {
            Describe();
            await _model.SaveAsync().ConfigureAwait(true);
        };
        _saveNew.Click += async (_, _) =>
        {
            Describe();
            await _model.SaveAsync(asNew: true).ConfigureAwait(true);
        };
        Drawing.Chosen += async type =>
        {
            if (_model.StartDrawing(type) is not { } drawing) return;
            var window = new FashionDrawWindow(drawing);
            DrawingOpened?.Invoke(window);
            await window.ShowDialog(_owner).ConfigureAwait(true);
            _model.EndDrawing();
        };
        _everyJob.IsCheckedChanged += (_, _) =>
        {
            if (!_filling) _model.ChooseEveryJob(_everyJob.IsChecked == true);
        };
        _takeOff.Click += (_, _) => _model.TakeOff();
        _remove.Click += async (_, _) =>
        {
            if (_model.Selected is { IsNew: false } piece && await AskWindow.ConfirmAsync(_owner, Loc.F(Str.FashionRemoveQuestion, piece.Name), Loc.T(Str.FashionRemoveDetail), Loc.T(Str.FashionRemove)).ConfigureAwait(true)) await _model.RemoveAsync().ConfigureAwait(true);
        };
        _wear.Click += async (_, _) =>
        {
            if (_model.ServersRunning && !await AskWindow.ConfirmAsync(_owner, Loc.T(Str.FashionRestartQuestion), Loc.T(Str.FashionRestartDetail), Loc.T(Str.FashionWearItNow)).ConfigureAwait(true)) return;
            await _model.WearNowAsync().ConfigureAwait(true);
        };
        _publish.Click += async (_, _) => await _model.PublishAsync().ConfigureAwait(true);
    }

    private void Chosen<T>(ComboBox box, Action<T> choose)
    {
        if (!_filling && box.SelectedItem is Choice<T> choice) choose(choice.Value);
    }

    private void Describe()
    {
        if (_filling || _model.Selected is null) return;
        _model.Describe(_name.Text ?? string.Empty, Number(_level.Text), Number(_price.Text));

        static int Number(string? text) => int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1;
    }

    private void Queue()
    {
        if (_queued) return;
        _queued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _queued = false;
            Refresh();
            if (_model.Data is not null && _model.Sellers.Count == 0 && !_model.Loading && !_sellersAsked)
            {
                _sellersAsked = true;
                _ = _model.LoadSellersAsync();
            }
        });
    }

    private sealed record Choice<T>(T Value, string Text)
    {
        public override string ToString() => Text;
    }
}
