using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace tPoseidon.Ui;

public static class GameSkin
{
    public const double PieceSize = 22;
    public const double PieceHit = 30;
    public const double ControlHeight = 19;
    public const double ScrollWidth = 12;
    public const double BoxSize = 12;

    public static void Register(Styles styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        Tokens.UseGameStyle();
        Skins.Register(styles);
        Face<Button>(styles, null, Tokens.Cream, Brushes.White, Tokens.Surface3, Tokens.TextPrimary, Tokens.FrameShade);
        Face<Button>(styles, "secondary", Tokens.Cream, Brushes.White, Tokens.Surface3, Tokens.TextPrimary, Tokens.FrameShade);
        Face<Button>(styles, "primary", Tokens.Orange, Brush("#FF9D4D"), Brush("#E6700F"), Brushes.White, Brush("#9C4A06"));
        Flat(styles);
        Tabs(styles);
        Inputs(styles);
        Scrolling(styles);
        Misc(styles);
        Resources(styles.Resources);
    }

    private static void Resources(IResourceDictionary resources)
    {
        var white = Brushes.White;
        var set = new Dictionary<string, IBrush>
        {
            ["TextControlBackground"] = white,
            ["TextControlBackgroundPointerOver"] = white,
            ["TextControlBackgroundFocused"] = white,
            ["TextControlBackgroundDisabled"] = Tokens.Surface3,
            ["TextControlBorderBrush"] = Tokens.Frame,
            ["TextControlBorderBrushPointerOver"] = Tokens.FrameShade,
            ["TextControlBorderBrushFocused"] = Brush("#5A5AA5"),
            ["TextControlForeground"] = Tokens.TextPrimary,
            ["TextControlForegroundPointerOver"] = Tokens.TextPrimary,
            ["TextControlForegroundFocused"] = Tokens.TextPrimary,
            ["TextControlPlaceholderForeground"] = Tokens.TextMuted,
            ["TextControlPlaceholderForegroundPointerOver"] = Tokens.TextMuted,
            ["TextControlPlaceholderForegroundFocused"] = Tokens.TextMuted,
            ["ComboBoxBackground"] = white,
            ["ComboBoxBackgroundPointerOver"] = white,
            ["ComboBoxBackgroundPressed"] = white,
            ["ComboBoxBackgroundFocused"] = white,
            ["ComboBoxBorderBrush"] = Tokens.Frame,
            ["ComboBoxBorderBrushPointerOver"] = Tokens.FrameShade,
            ["ComboBoxBorderBrushPressed"] = Brush("#5A5AA5"),
            ["ComboBoxDropDownBackground"] = Tokens.Surface0,
            ["ComboBoxDropDownBorderBrush"] = Tokens.Frame,
            ["ScrollBarThumbFill"] = Tokens.Frame,
            ["ScrollBarThumbFillPointerOver"] = Tokens.FrameShade,
            ["ScrollBarThumbFillPressed"] = Tokens.Outline,
            ["ScrollBarTrackFill"] = Tokens.Surface1,
            ["ScrollBarTrackFillPointerOver"] = Tokens.Surface1,
            ["ScrollBarTrackStroke"] = Tokens.BorderSubtle,
            ["ScrollBarTrackStrokePointerOver"] = Tokens.BorderSubtle,
            ["ScrollBarButtonArrowForeground"] = Tokens.TextPrimary,
            ["ScrollBarButtonArrowForegroundPointerOver"] = Tokens.Accent,
            ["ScrollBarButtonArrowForegroundPressed"] = Tokens.Outline,
            ["SliderTrackValueFill"] = Tokens.Pink,
            ["SliderTrackValueFillPointerOver"] = Tokens.Pink,
            ["SliderTrackValueFillPressed"] = Tokens.Pink,
            ["SliderTrackFill"] = Tokens.Surface3,
            ["SliderTrackFillPointerOver"] = Tokens.Surface3,
            ["SliderTrackFillPressed"] = Tokens.Surface3,
            ["SliderThumbBackground"] = Tokens.Pink,
            ["SliderThumbBackgroundPointerOver"] = Brush("#FF85A6"),
            ["SliderThumbBackgroundPressed"] = Brush("#E85A82"),
            ["CheckBoxCheckBackgroundFillUnchecked"] = white,
            ["CheckBoxCheckBackgroundFillUncheckedPointerOver"] = white,
            ["CheckBoxCheckBackgroundFillUncheckedPressed"] = Tokens.Surface3,
            ["CheckBoxCheckBackgroundStrokeUnchecked"] = Tokens.FrameShade,
            ["CheckBoxCheckBackgroundStrokeUncheckedPointerOver"] = Tokens.Outline,
            ["CheckBoxCheckBackgroundFillChecked"] = Tokens.Pink,
            ["CheckBoxCheckBackgroundFillCheckedPointerOver"] = Brush("#FF85A6"),
            ["CheckBoxCheckBackgroundFillCheckedPressed"] = Brush("#E85A82"),
            ["CheckBoxCheckBackgroundStrokeChecked"] = Tokens.Outline,
            ["CheckBoxCheckGlyphForegroundChecked"] = white,
            ["CheckBoxForegroundUnchecked"] = Tokens.TextPrimary,
            ["CheckBoxForegroundUncheckedPointerOver"] = Tokens.TextPrimary,
            ["CheckBoxForegroundChecked"] = Tokens.TextPrimary,
            ["CheckBoxForegroundCheckedPointerOver"] = Tokens.TextPrimary,
            ["MenuFlyoutPresenterBackground"] = Tokens.Surface0,
            ["MenuFlyoutPresenterBorderBrush"] = Tokens.Frame,
            ["MenuFlyoutItemBackgroundPointerOver"] = Tokens.Surface3,
            ["MenuFlyoutItemForeground"] = Tokens.TextPrimary,
            ["MenuFlyoutItemForegroundPointerOver"] = Tokens.TextPrimary,
        };
        foreach (var (key, brush) in set)
        {
            resources[key] = brush;
        }
    }

    public static IBrush Brush(string hex) => Tokens.Brush(hex);

    private static void Face<T>(Styles styles, string? cls, IBrush normal, IBrush hover, IBrush pressed, IBrush text, IBrush edge)
        where T : TemplatedControl
    {
        styles.Add(State<T>(cls, null, normal, text, edge, BevelUp));
        styles.Add(State<T>(cls, ":pointerover", hover, text, edge, BevelUp));
        styles.Add(State<T>(cls, ":pressed", pressed, text, edge, BevelDown));
        styles.Add(State<T>(cls, ":disabled", Tokens.Surface1, Tokens.TextMuted, Tokens.BorderSubtle, default));
    }

    private static readonly BoxShadows BevelUp = BoxShadows.Parse("inset 0 1 0 0 #FFFFFF, inset 0 -1 0 0 #5252733F");
    private static readonly BoxShadows BevelDown = BoxShadows.Parse("inset 0 1 0 0 #5252733F");

    private static Style State<T>(string? cls, string? pseudo, IBrush background, IBrush text, IBrush edge, BoxShadows shadow)
        where T : TemplatedControl
    {
        var style = new Style(x =>
        {
            var s = x.OfType<T>();
            if (cls is not null)
            {
                s = s.Class(cls);
            }

            if (pseudo is not null)
            {
                s = s.Class(pseudo);
            }

            return s.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        });
        style.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, background));
        style.Setters.Add(new Setter(ContentPresenter.BorderBrushProperty, edge));
        style.Setters.Add(new Setter(ContentPresenter.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(ContentPresenter.CornerRadiusProperty, new CornerRadius(3)));
        style.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, text));
        style.Setters.Add(new Setter(ContentPresenter.BoxShadowProperty, shadow));
        return style;
    }

    private static void Flat(Styles styles)
    {
        void One(string? pseudo, IBrush background, IBrush edge, BoxShadows shadow)
        {
            var style = new Style(x =>
            {
                var s = x.OfType<Button>().Class("flat");
                if (pseudo is not null)
                {
                    s = s.Class(pseudo);
                }

                return s.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
            });
            style.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, background));
            style.Setters.Add(new Setter(ContentPresenter.BorderBrushProperty, edge));
            style.Setters.Add(new Setter(ContentPresenter.CornerRadiusProperty, new CornerRadius(3)));
            style.Setters.Add(new Setter(ContentPresenter.BoxShadowProperty, shadow));
            if (pseudo != ":disabled")
            {
                style.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, Tokens.TextPrimary));
            }
            else
            {
                style.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, Tokens.TextMuted));
            }

            styles.Add(style);
        }

        One(null, Brushes.Transparent, Brushes.Transparent, default);
        One(":pointerover", Tokens.Surface3, Brushes.Transparent, default);
        One(":pressed", Tokens.Frame, Brushes.Transparent, default);
        One(":disabled", Brushes.Transparent, Brushes.Transparent, default);
    }

    private static void Tabs(Styles styles)
    {
        Style Chip(string? pseudo, IBrush background, IBrush text)
        {
            var style = new Style(x =>
            {
                var s = x.OfType<ToggleButton>().Class("chip");
                if (pseudo is not null)
                {
                    foreach (var part in pseudo.Split(':', StringSplitOptions.RemoveEmptyEntries))
                    {
                        s = s.Class(":" + part);
                    }
                }

                return s.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
            });
            style.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, background));
            style.Setters.Add(new Setter(ContentPresenter.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(ContentPresenter.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(ContentPresenter.CornerRadiusProperty, new CornerRadius(8)));
            style.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, text));
            style.Setters.Add(new Setter(ContentPresenter.BoxShadowProperty, default(BoxShadows)));
            return style;
        }

        styles.Add(Chip(null, Brushes.Transparent, Tokens.TextPrimary));
        styles.Add(Chip("pointerover", Tokens.Surface3, Tokens.TextPrimary));
        styles.Add(Chip("pressed", Tokens.Surface3, Tokens.TextPrimary));
        styles.Add(Chip("checked", Tokens.Pink, Brushes.White));
        styles.Add(Chip("checked:pointerover", Brush("#FF85A6"), Brushes.White));
        styles.Add(Chip("checked:pressed", Brush("#E85A82"), Brushes.White));
    }

    private static void Inputs(Styles styles)
    {
        Style Edit(string? pseudo, IBrush edge)
        {
            var style = new Style(x =>
            {
                var s = x.OfType<TextBox>();
                if (pseudo is not null)
                {
                    s = s.Class(pseudo);
                }

                return s.Template().OfType<Border>().Name("PART_BorderElement");
            });
            style.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Border.BorderBrushProperty, edge));
            style.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(2)));
            return style;
        }

        styles.Add(Edit(null, Tokens.Frame));
        styles.Add(Edit(":pointerover", Tokens.FrameShade));
        styles.Add(Edit(":focus", Brush("#5A5AA5")));
        styles.Add(Edit(":disabled", Tokens.Surface3));
        var text = new Style(x => x.OfType<TextBox>());
        text.Setters.Add(new Setter(TextBox.CaretBrushProperty, Brush("#5A5AA5")));
        text.Setters.Add(new Setter(TextBox.SelectionBrushProperty, new SolidColorBrush(Color.Parse("#9C9CD6"), 0.6)));
        text.Setters.Add(new Setter(TextBox.SelectionForegroundBrushProperty, Tokens.TextPrimary));
        text.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Tokens.TextPrimary));
        text.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(6, 1)));
        styles.Add(text);
        var combo = new Style(x => x.OfType<ComboBox>());
        combo.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(6, 1, 0, 1)));
        combo.Setters.Add(new Setter(Layoutable.MinHeightProperty, 0.0));
        styles.Add(combo);
    }

    private static void Scrolling(Styles styles)
    {
        var viewer = new Style(x => x.OfType<ScrollViewer>());
        viewer.Setters.Add(new Setter(ScrollViewer.AllowAutoHideProperty, false));
        styles.Add(viewer);
        var bar = new Style(x => x.OfType<ScrollBar>());
        bar.Setters.Add(new Setter(ScrollBar.AllowAutoHideProperty, false));
        bar.Setters.Add(new Setter(Layoutable.MinWidthProperty, ScrollWidth));
        bar.Setters.Add(new Setter(Layoutable.MinHeightProperty, ScrollWidth));
        bar.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Tokens.Surface1));
        styles.Add(bar);
        var thumb = new Style(x => x.OfType<ScrollBar>().Template().OfType<Thumb>());
        thumb.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Tokens.Frame));
        thumb.Setters.Add(new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(2)));
        styles.Add(thumb);
        var thumbFace = new Style(x => x.OfType<ScrollBar>().Template().OfType<Thumb>().Template().OfType<Border>());
        thumbFace.Setters.Add(new Setter(Border.BackgroundProperty, Tokens.Frame));
        thumbFace.Setters.Add(new Setter(Border.BorderBrushProperty, Tokens.Outline));
        thumbFace.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1)));
        thumbFace.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(2)));
        styles.Add(thumbFace);
    }

    private static void Misc(Styles styles)
    {
        var tip = new Style(x => x.OfType<ToolTip>());
        tip.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Tokens.NavyPanel));
        tip.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Brushes.White));
        tip.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, Tokens.Outline));
        tip.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)));
        tip.Setters.Add(new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(2)));
        styles.Add(tip);
        var item = new Style(x => x.OfType<ListBoxItem>().Class(":selected").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"));
        item.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Color.Parse("#9C9CD6"), 0.5)));
        item.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, Tokens.TextPrimary));
        styles.Add(item);
        var itemOver = new Style(x => x.OfType<ListBoxItem>().Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"));
        itemOver.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, Tokens.Surface1));
        styles.Add(itemOver);
    }

    public static int WholeScale(double renderScaling) => Math.Max(1, (int)Math.Round(renderScaling, MidpointRounding.AwayFromZero));
}
