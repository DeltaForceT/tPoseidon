using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Panel;

public sealed record PieceDraw(string File, int Index, PieceRect Target);

public sealed class ClientPieceSurface : Control
{
    private static readonly IBrush Vacant = new SolidColorBrush(Color.Parse("#E4DFD3"));
    private static readonly IPen VacantLine = new Pen(new SolidColorBrush(Color.Parse("#B9B2A1")), 1);

    private readonly Func<ClientArtLibrary?> _library;
    private readonly List<PieceDraw> _draws = [];
    private readonly List<PieceRect> _vacant = [];

    public ClientPieceSurface(Func<ClientArtLibrary?> library)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        IsHitTestVisible = false;
    }

    public IReadOnlyList<PieceDraw> Draws => _draws;

    public bool HasArt => _library() is not null;

    public void Clear()
    {
        _draws.Clear();
        _vacant.Clear();
        InvalidateVisual();
    }

    public void Place(string file, int index, PieceRect target)
    {
        _draws.Add(new PieceDraw(file, index, target));
        InvalidateVisual();
    }

    public void PlaceAt(string file, int index, int x, int y)
    {
        if (_library() is { } library && library.Image(file, index) is { } picture)
        {
            _draws.Add(new PieceDraw(file, index, new PieceRect(x, y, picture.Width, picture.Height)));
        }

        InvalidateVisual();
    }

    public void Slice9(string file, IReadOnlyList<int> pieces, PieceRect target)
    {
        if (_library() is not { } library)
        {
            _vacant.Add(target);
            InvalidateVisual();
            return;
        }

        var sizes = pieces.Select(index => library.Image(file, index)).ToArray();
        if (sizes.Any(picture => picture is null))
        {
            _vacant.Add(target);
            InvalidateVisual();
            return;
        }

        var left = sizes[0]!.Width;
        var right = sizes[2]!.Width;
        var top = sizes[0]!.Height;
        var bottom = sizes[6]!.Height;
        var columns = new[] { (target.X, left), (target.X + left, target.Width - left - right), (target.X + target.Width - right, right) };
        var rows = new[] { (target.Y, top), (target.Y + top, target.Height - top - bottom), (target.Y + target.Height - bottom, bottom) };
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                _draws.Add(new PieceDraw(file, pieces[row * 3 + column], new PieceRect(columns[column].Item1, rows[row].Item1, columns[column].Item2, rows[row].Item2)));
            }
        }

        InvalidateVisual();
    }

    public void Slice3(string file, IReadOnlyList<int> pieces, PieceRect target)
    {
        if (_library() is not { } library || pieces.Select(index => library.Image(file, index)).Any(picture => picture is null))
        {
            _vacant.Add(target);
            InvalidateVisual();
            return;
        }

        var left = library.Image(file, pieces[0])!.Width;
        var right = library.Image(file, pieces[2])!.Width;
        _draws.Add(new PieceDraw(file, pieces[0], new PieceRect(target.X, target.Y, left, target.Height)));
        _draws.Add(new PieceDraw(file, pieces[1], new PieceRect(target.X + left, target.Y, target.Width - left - right, target.Height)));
        _draws.Add(new PieceDraw(file, pieces[2], new PieceRect(target.X + target.Width - right, target.Y, right, target.Height)));
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        foreach (var target in _vacant)
        {
            context.DrawRectangle(Vacant, VacantLine, new Rect(target.X, target.Y, target.Width, target.Height));
        }

        if (_library() is not { } library)
        {
            return;
        }

        using var _ = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None });
        foreach (var draw in _draws)
        {
            if (draw.Target.Width <= 0 || draw.Target.Height <= 0 || library.Image(draw.File, draw.Index) is not { } picture)
            {
                continue;
            }

            context.DrawImage(GmBitmaps.Of(picture), new Rect(0, 0, picture.Width, picture.Height), new Rect(draw.Target.X, draw.Target.Y, draw.Target.Width, draw.Target.Height));
        }
    }
}
