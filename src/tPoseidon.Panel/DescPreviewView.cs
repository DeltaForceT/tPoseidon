using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using tPoseidon.Core.Common;
using tPoseidon.Core.Translator.Preview;

namespace tPoseidon.Panel;

public sealed class DescPreviewView : StackPanel
{
    public const int Zoom = 2;

    private readonly DescPreviewModel _model;
    private readonly Image _image = new() { Stretch = Stretch.Fill, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, IsVisible = false };
    private readonly TextBlock _status = new() { Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _warnings = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };

    public DescPreviewView(DescPreviewModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 6;
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.None);
        Children.Add(_status);
        Children.Add(_image);
        Children.Add(_warnings);
        _model.Changed += OnChanged;
        Sync();
    }

    public DescPreviewModel Model => _model;

    public Image Picture => _image;

    public TextBlock Status => _status;

    public TextBlock Warnings => _warnings;

    public static string Describe(PreviewWarning warning)
    {
        ArgumentNullException.ThrowIfNull(warning);
        var place = Loc.T(warning.Where switch
        {
            "name" => Str.DescPrevWhereName,
            "use" => Str.DescPrevWhereUse,
            "message" => Str.DescPrevWhereMessage,
            "title" => Str.DescPrevWhereTitle,
            "sender" => Str.DescPrevWhereSender,
            "levelline" => Str.DescPrevWhereLevel,
            "font" => Str.DescPrevWhereFont,
            _ => Str.DescPrevWhereComment,
        });
        return warning.Kind switch
        {
            PreviewWarningKind.Check => Loc.F(Str.DescPrevWarnCheck, place, warning.Detail),
            PreviewWarningKind.LiteralTag => Loc.F(Str.DescPrevWarnTag, place, warning.Detail),
            PreviewWarningKind.WordTooWide => Loc.F(Str.DescPrevWarnWord, place, warning.Detail),
            PreviewWarningKind.LineTooWide => Loc.F(Str.DescPrevWarnWide, place, warning.Detail),
            PreviewWarningKind.BufferFull => Loc.F(Str.DescPrevWarnBuffer, place, warning.Detail),
            PreviewWarningKind.BoxOverflow => Loc.F(Str.DescPrevWarnOverflow, place, warning.Detail),
            PreviewWarningKind.NoFont => Loc.T(Str.DescPrevNoFont),
            _ => Loc.F(Str.DescPrevWarnCheck, place, warning.Detail),
        };
    }

    private void OnChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Sync();
        }
        else
        {
            Dispatcher.UIThread.Post(Sync);
        }
    }

    private void Sync()
    {
        var result = _model.Result;
        _status.Text = _model.State switch
        {
            DescPreviewState.NoClient => Loc.T(Str.DescPrevNoClient),
            DescPreviewState.Loading when result is null => Loc.T(Str.DescPrevLoading),
            DescPreviewState.Failed => Loc.F(Str.DescPrevFailed, _model.Failure),
            _ => string.Empty,
        };
        _status.IsVisible = _status.Text.Length > 0;
        if (result is null || _model.State is DescPreviewState.NoClient or DescPreviewState.Idle or DescPreviewState.Failed)
        {
            _image.IsVisible = false;
            _warnings.Text = string.Empty;
            return;
        }

        _image.Source = GmBitmaps.Of(result.Picture);
        _image.Width = result.Width * Zoom;
        _image.Height = result.Height * Zoom;
        _image.IsVisible = true;
        _image.Opacity = _model.State == DescPreviewState.Loading ? 0.55 : 1;
        _warnings.Text = string.Join('\n', result.Warnings.Select(Describe).Distinct(StringComparer.Ordinal));
    }
}
