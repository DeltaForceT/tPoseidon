using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Outfits;
using tPoseidon.Core.ClientArt.Studio;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed record DrawingView(int Index, string Label, int? Degrees, bool BehindBody, ClientPicture? Character, ClientPicture? Original);

public sealed class FashionDrawing
{
    private readonly FashionModel _model;
    private readonly FashionData _data;
    private readonly FashionPiece _before;
    private readonly IReadOnlyList<OutfitView> _places;

    internal FashionDrawing(FashionModel model, FashionData data, FashionPiece piece, FashionArt art, OutfitLook look)
    {
        _model = model;
        _data = data;
        _before = piece;
        Board = new DrawingBoard(art);
        _places = data.Renderer.Views(look.CharacterType, piece.Base.PivotKey, piece.Base.SubType, ArtRoom.Sprite(art));
        var order = _places.OrderBy(view => view.Degrees is { } degrees ? Math.Abs(degrees) : int.MaxValue).ThenBy(view => view.Image).ToList();
        var counts = order.GroupBy(NameOf).ToDictionary(group => group.Key, group => group.Count());
        var numbers = new Dictionary<Str, int>();
        var views = new List<DrawingView>();
        foreach (var place in order)
        {
            var name = NameOf(place);
            var number = numbers[name] = numbers.GetValueOrDefault(name) + 1;
            var picture = art.Pictures[place.Image];
            views.Add(new DrawingView(
                place.Image,
                counts[name] > 1 ? Loc.F(Str.DrawViewNumber, Loc.T(name), number) : Loc.T(name),
                place.Degrees,
                place.BehindBody,
                data.Renderer.Around(look, place, picture.Width, picture.Height, 0, withBody: true),
                Worn(place, piece.Base)));
        }

        Views = views;
        Board.Choose(views[0].Index);
        Board.Edited += () => _model.UseArt(Type, Board.Art());
    }

    public DrawingBoard Board { get; }

    public FashionModel Model => _model;

    public IReadOnlyList<DrawingView> Views { get; }

    public DrawingView View => Views.First(view => view.Index == Board.View);

    public int Type => _before.Base.Type;

    public string Name => _before.Name;

    public async Task LearnColorsAsync() => Board.Use(await _model.ColorSetsAsync().ConfigureAwait(true));

    public void Choose(DrawingView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Board.Choose(view.Index);
        if (view.Degrees is { } degrees) _model.Turn(OutfitRules.FrontDirection + degrees / 45 - _model.Direction);
    }

    public void Step(int steps)
    {
        var at = Views.ToList().FindIndex(view => view.Index == Board.View);
        Choose(Views[(((at + steps) % Views.Count) + Views.Count) % Views.Count]);
    }

    public IReadOnlyList<FashionBase> Parts(string search)
    {
        ArgumentNullException.ThrowIfNull(search);
        var text = search.Trim();
        return _model.PiecesFor(Type)
            .Where(item => text.Length == 0 || item.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .DistinctBy(item => item.EquipFile.Trim().ToUpperInvariant())
            .ToList();
    }

    public ClientPicture? Look(FashionBase part) => Worn(_places[Board.View], part);

    public void Add(FashionBase part, bool behind) => Board.Add(_places.Select(place => Worn(place, part)).ToList(), behind);

    public bool AddHere(FashionBase part)
    {
        if (Look(part) is not { IsBlank: false } picture) return false;
        Board.Place(picture);
        return true;
    }

    public IReadOnlyList<Rgb> PieceColors(int most)
    {
        var counts = new Dictionary<Rgb, int>();
        foreach (var picture in Board.Pictures)
        {
            for (var at = 0; at < picture.Rgba.Length; at += 4)
            {
                if (picture.Rgba[at + 3] < 128) continue;
                var color = new Rgb(picture.Rgba[at], picture.Rgba[at + 1], picture.Rgba[at + 2]);
                counts[color] = counts.GetValueOrDefault(color) + 1;
            }
        }

        return counts.OrderByDescending(entry => entry.Value).Take(most).Select(entry => entry.Key).OrderBy(color => Shade.Of(color).Light).ToList();
    }

    public void Discard() => _model.Restore(_before);

    private static Str NameOf(OutfitView view) => view.Degrees is not { } degrees ? Str.DrawViewExtra : Math.Abs(degrees) switch
    {
        0 => Str.DrawViewFront,
        45 => Str.DrawViewFrontSide,
        90 => Str.DrawViewSide,
        135 => Str.DrawViewBackSide,
        _ => Str.DrawViewBack,
    };

    private ClientPicture? Worn(OutfitView place, FashionBase piece)
    {
        var picture = Board.Pictures[place.Image];
        return _data.Renderer.Around(new OutfitLook(_model.CharacterType, _model.Hair, [piece.ToPiece()]), place, picture.Width, picture.Height, 0, withBody: false);
    }
}
