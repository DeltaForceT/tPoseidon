using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed class NpcPreviewView : Border
{
    private static readonly IBrush Lilac = Tokens.Brush("#BDC6EF");
    private static readonly IBrush LilacText = Tokens.Brush("#1D1A33");

    private readonly StackPanel _window = new();
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, Margin = new Thickness(8, 3), FontSize = Tokens.FontSizeBody };
    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextPrimary, FontSize = Tokens.FontSizeBody + 1, MinHeight = 44, Margin = new Thickness(10, 8, 10, 6) };
    private readonly StackPanel _options = new() { Margin = new Thickness(8, 2, 8, 8) };
    private readonly TextBlock _note = new() { Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 10, 6) };
    private readonly StackPanel _effects = new() { Margin = new Thickness(10, 0, 10, 6), Spacing = 1 };
    private readonly TextBox _level = GmKit.Box(string.Empty, 56);
    private readonly TextBox _money = GmKit.Box(string.Empty, 90);
    private readonly CheckBox _items = new() { Content = Loc.T(MapStr.PreviewHasItems), FontSize = Tokens.FontSizeCaption, MinHeight = 0, Padding = new Thickness(6, 0) };
    private readonly Button _back = GmKit.Plain(Loc.T(MapStr.PreviewBack));
    private readonly Button _restart = GmKit.Plain(Loc.T(MapStr.PreviewRestart));
    private readonly List<Button> _optionButtons = [];
    private DialoguePreviewSession? _session;
    private Func<string>? _scriptText;
    private Func<IReadOnlyList<tPoseidon.Core.Game.Scripting.Library.ScriptSource>>? _extras;
    private string _npcName = string.Empty;

    public NpcPreviewView()
    {
        Background = Tokens.Surface1;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(8, 6);
        _level.Text = PreviewSample.Default.Level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _money.Text = PreviewSample.Default.Money.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _items.IsChecked = PreviewSample.Default.HasItems;
        var titleBar = new Border { Background = Tokens.Frame, Child = _title, CornerRadius = new CornerRadius(3, 3, 0, 0) };
        var body = new StackPanel { Children = { _text, _effects, _note, _options } };
        _window.Children.Add(titleBar);
        _window.Children.Add(new Border { Background = Tokens.Surface0, BorderBrush = Tokens.FrameShade, BorderThickness = new Thickness(1, 0, 1, 1), Child = body, MinHeight = 120 });
        _back.Click += (_, _) =>
        {
            _session?.Back();
            Render();
        };
        _restart.Click += (_, _) =>
        {
            _session?.Restart();
            Render();
        };
        _level.TextChanged += (_, _) => SampleChanged();
        _money.TextChanged += (_, _) => SampleChanged();
        _items.IsCheckedChanged += (_, _) => SampleChanged();
        var sample = GmKit.Line(Caption(MapStr.PreviewLevel), _level, Caption(MapStr.PreviewMoney), _money, _items);
        var controls = GmKit.Line(_back, _restart);
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = Loc.T(MapStr.PreviewHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption });
        stack.Children.Add(_window);
        stack.Children.Add(controls);
        stack.Children.Add(sample);
        Child = stack;
    }

    public DialoguePreviewSession? Session => _session;

    public string ShownText => _text.Text ?? string.Empty;

    public string ShownNote => _note.Text ?? string.Empty;

    public IReadOnlyList<string> ShownOptions => _optionButtons.Select(button => button.Tag as string ?? string.Empty).ToList();

    public IReadOnlyList<Button> OptionButtons => _optionButtons;

    public PreviewKind? ShownKind => _session?.Current.Kind;

    public Avalonia.Controls.Panel EffectsHost => _effects;

    public void Bind(Func<string> scriptText, string npcName, Func<IReadOnlyList<tPoseidon.Core.Game.Scripting.Library.ScriptSource>>? extras = null)
    {
        _scriptText = scriptText;
        _npcName = npcName;
        _extras = extras;
        Rebuild(keepPath: false);
    }

    public void Rebuild(bool keepPath = true)
    {
        if (_scriptText is null) return;
        var path = keepPath && _session is not null ? _session.Choices.ToList() : [];
        _session = new DialoguePreviewSession(_scriptText(), Sample(), _extras?.Invoke());
        foreach (var step in path)
        {
            var before = _session.Choices.Count;
            if (_session.Current.Kind == PreviewKind.Next) _session.Advance();
            else if (_session.Current.Kind == PreviewKind.Menu) _session.Choose(step);
            if (_session.Choices.Count == before) break;
        }

        Render();
    }

    private static TextBlock Caption(MapStr key) => new() { Text = Loc.T(key), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 6) };

    private PreviewSample Sample()
    {
        _ = long.TryParse(_level.Text, out var level);
        _ = long.TryParse(_money.Text, out var money);
        return new PreviewSample(PreviewSample.Default.PlayerName, level, money, _items.IsChecked == true);
    }

    private void SampleChanged()
    {
        Rebuild();
    }

    private void Render()
    {
        _title.Text = _npcName;
        _options.Children.Clear();
        _optionButtons.Clear();
        _effects.Children.Clear();
        _note.Text = string.Empty;
        _back.IsEnabled = _session?.CanGoBack == true;
        if (_session is null) return;
        var page = _session.Current;
        _text.Text = page.Text;
        switch (page.Kind)
        {
            case PreviewKind.Menu:
                var box = new Border { Background = Lilac, CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 4) };
                var list = new StackPanel { Spacing = 2 };
                for (var i = 0; i < page.Options.Count; i++)
                {
                    var index = i;
                    var option = new Button { Tag = page.Options[i], Content = new TextBlock { Text = "\u25C6 " + page.Options[i], Foreground = LilacText, FontSize = Tokens.FontSizeBody }, Background = Brushes.Transparent, Padding = new Thickness(4, 2), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, MinHeight = 0 };
                    option.Click += (_, _) =>
                    {
                        _session.Choose(index);
                        Render();
                    };
                    _optionButtons.Add(option);
                    list.Children.Add(option);
                }

                box.Child = list;
                _options.Children.Add(box);
                break;
            case PreviewKind.Next:
                _options.Children.Add(Pager(MapStr.PreviewNextButton, () => _session.Advance()));
                break;
            case PreviewKind.Close:
                _options.Children.Add(Pager(MapStr.PreviewCloseButton, () => _session.Restart()));
                break;
            case PreviewKind.Window:
                _note.Text = Loc.F(MapStr.PreviewWindow, string.Join(", ", page.Effects.Select(Describe)));
                break;
            case PreviewKind.Fallback:
                _note.Text = Loc.T(MapStr.PreviewFallback);
                break;
            case PreviewKind.End:
                _note.Text = Loc.T(MapStr.PreviewEnded);
                break;
            default:
                _note.Text = page.Error;
                _note.Foreground = Tokens.Warning;
                break;
        }

        if (page.Kind != PreviewKind.Error) _note.Foreground = Tokens.TextSecondary;
        if (page.Kind != PreviewKind.Window)
        {
            foreach (var effect in page.Effects)
            {
                _effects.Children.Add(new TextBlock { Text = "\u2022 " + Describe(effect), Foreground = Tokens.Success, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap });
            }
        }
    }

    private Button Pager(MapStr label, Action action)
    {
        var button = GmKit.Plain(Loc.T(label), primary: true);
        button.HorizontalAlignment = HorizontalAlignment.Right;
        button.Click += (_, _) =>
        {
            action();
            Render();
        };
        _optionButtons.Add(button);
        return button;
    }

    public static string Describe(PreviewEffect effect) => effect.Kind switch
    {
        PreviewEffectKind.GiveMoney => Loc.F(MapStr.EffectGiveMoney, effect.First),
        PreviewEffectKind.TakeMoney => Loc.F(MapStr.EffectTakeMoney, effect.First),
        PreviewEffectKind.GiveMyShopCash => Loc.F(MapStr.EffectGiveMyShopCash, effect.First),
        PreviewEffectKind.TakeMyShopCash => Loc.F(MapStr.EffectTakeMyShopCash, effect.First),
        PreviewEffectKind.GiveExp => Loc.F(MapStr.EffectGiveExp, effect.First),
        PreviewEffectKind.GiveTm => Loc.F(MapStr.EffectGiveTm, effect.First),
        PreviewEffectKind.GiveItem => Loc.F(MapStr.EffectGiveItem, effect.Second, effect.First),
        PreviewEffectKind.TakeItem => Loc.F(MapStr.EffectTakeItem, effect.Second, effect.First),
        PreviewEffectKind.QuestState => Loc.F(MapStr.EffectQuestState, effect.Text, effect.First),
        PreviewEffectKind.Variable => Loc.F(MapStr.EffectVariable, effect.Text, effect.First),
        PreviewEffectKind.Warp => Loc.F(MapStr.EffectWarp, effect.First, effect.Second, effect.Third),
        PreviewEffectKind.Function => NpcServices.All.FirstOrDefault(service => !service.IsShop && service.Function == effect.First) is { } service ? Loc.F(MapStr.EffectWindow, Loc.T(service.Name)) : Loc.F(MapStr.EffectFunction, effect.First),
        PreviewEffectKind.Shop => Loc.F(MapStr.EffectShop, effect.First),
        _ => Loc.F(MapStr.EffectTell, effect.Text),
    };
}
