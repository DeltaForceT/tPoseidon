using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Panel;

public sealed class FashionColorsView : StackPanel
{
    private static readonly string[] Swatches =
    [
        "#C62F38", "#E8663D", "#F0A03C", "#F2CE4B", "#A9C94A", "#4FA65A", "#2F8F83", "#4FB7D9", "#3E74D1", "#34407F",
        "#7A55C7", "#B565C9", "#EE8FB7", "#D94A86", "#8A5A3B", "#C9A27C", "#F3E9D8", "#C9CED6", "#7C8592", "#2B2E38",
    ];

    private readonly FashionModel _model;
    private readonly FashionStage _stage;
    private readonly CheckBox _together = new() { Content = Loc.T(Str.FashionTogether) };
    private readonly WrapPanel _swatches = new() { Orientation = Orientation.Horizontal };
    private readonly TextBox _hex = GmKit.Box("#RRGGBB", 90);
    private readonly Button _pick = GmKit.Plain(Loc.T(Str.FashionPickColor));
    private readonly Button _dice = GmKit.Plain(Loc.T(Str.FashionDice), primary: true);
    private readonly Button _reset = GmKit.Plain(Loc.T(Str.FashionOriginalColors));
    private readonly Slider _hue = Bar(-ColorChange.MaxHue, ColorChange.MaxHue);
    private readonly Slider _saturation = Bar(-ColorChange.MaxStep, ColorChange.MaxStep);
    private readonly Slider _brightness = Bar(-ColorChange.MaxStep, ColorChange.MaxStep);
    private bool _filling;

    public FashionColorsView(FashionModel model, FashionStage stage)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _stage = stage ?? throw new ArgumentNullException(nameof(stage));
        Spacing = 4;
        Children.Add(_together);
        foreach (var text in Swatches)
        {
            if (!Rgb.TryParse(text, out var color)) continue;
            var swatch = new Button { Width = 24, Height = 24, MinHeight = 0, MinWidth = 0, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4), Background = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue)), BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5) };
            ToolTip.SetTip(swatch, text);
            swatch.Click += (_, _) => _model.SetChange(ColorChange.From(color));
            _swatches.Children.Add(swatch);
        }

        Children.Add(_swatches);
        Children.Add(GmKit.Line(GmKit.Field(Loc.T(Str.FashionExactColor), _hex), _pick, _dice, _reset));
        Children.Add(Row(Str.FashionHue, _hue));
        Children.Add(Row(Str.FashionSaturation, _saturation));
        Children.Add(Row(Str.FashionBrightness, _brightness));
        _together.IsCheckedChanged += (_, _) =>
        {
            if (!_filling) _model.ChooseTogether(_together.IsChecked == true);
        };
        _hex.TextChanged += (_, _) =>
        {
            if (!_filling && Rgb.TryParse(_hex.Text?.Trim(), out var color)) _model.SetChange(ColorChange.From(color));
        };
        _pick.Click += (_, _) =>
        {
            _stage.Picking = true;
            _pick.Content = Loc.T(Str.FashionNowClick);
        };
        _stage.Picked += () => _pick.Content = Loc.T(Str.FashionPickColor);
        _dice.Click += (_, _) => _model.RandomColor();
        _reset.Click += (_, _) => _model.SetChange(ColorChange.None);
        foreach (var slider in new[] { _hue, _saturation, _brightness }) slider.ValueChanged += (_, _) => Slide();
    }

    public CheckBox TogetherBox => _together;

    public IReadOnlyList<Button> SwatchButtons => _swatches.Children.OfType<Button>().ToList();

    public TextBox HexBox => _hex;

    public Button PickButton => _pick;

    public Button DiceButton => _dice;

    public Button ResetButton => _reset;

    public Slider HueSlider => _hue;

    public void Refresh()
    {
        _filling = true;
        try
        {
            var piece = _model.Selected;
            var change = piece?.Change ?? ColorChange.None;
            IsEnabled = piece is not null || _model.Together;
            _together.IsChecked = _model.Together;
            _hue.Value = change.Hue;
            _saturation.Value = change.Saturation;
            _brightness.Value = change.Brightness;
            if (!_hex.IsFocused) _hex.Text = change.Shades.Count == 4 ? change.Shades[2].ToString() : string.Empty;
        }
        finally
        {
            _filling = false;
        }
    }

    private static Slider Bar(int from, int to)
    {
        var bar = new Slider { Minimum = from, Maximum = to, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 320, MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Left };
        bar.Resources["SliderPreContentMargin"] = new GridLength(4);
        bar.Resources["SliderPostContentMargin"] = new GridLength(4);
        return bar;
    }

    private static StackPanel Row(Str label, Slider slider)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 30 };
        row.Children.Add(new TextBlock { Text = Loc.T(label), Width = 110, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary });
        slider.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(slider);
        return row;
    }

    private void Slide()
    {
        if (_filling) return;
        var shades = _model.Selected?.Change.Shades ?? [];
        _model.SetChange(new ColorChange(shades, (int)_hue.Value, (int)_saturation.Value, (int)_brightness.Value));
    }
}
