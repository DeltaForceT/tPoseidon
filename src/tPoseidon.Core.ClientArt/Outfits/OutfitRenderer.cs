using tPoseidon.Core.Common;

namespace tPoseidon.Core.ClientArt.Outfits;

public sealed record OutfitPiece(int ItemId, int Type, int SubType, uint PivotKey, string EquipFile, string PartFile, uint HideMask = 0)
{
    public byte[]? PartPalette { get; init; }

    public NriFile? EquipSprite { get; init; }
}

public sealed record OutfitLook(int CharacterType, int Hair, IReadOnlyList<OutfitPiece> Pieces);

public sealed record OutfitFrame(ClientPicture Picture, int DelayMs, IReadOnlyList<short> Owners);

public sealed record OutfitView(int Image, int? Degrees, bool BehindBody, int BodyAnimation, int BodyFrame, NriLayer? Layer, PivotEntry? Place);

public sealed class OutfitRenderer
{
    public const int CanvasWidth = 180;
    public const int CanvasHeight = 170;
    public const int FootX = 90;
    public const int FootY = 136;
    public const short NoOwner = 0;
    private const int OpaqueFrom = 24;
    private const int OtherPose = 8;

    private readonly string _clientFolder;
    private readonly Action<string> _unreadable;
    private readonly Dictionary<string, NriFile?> _sprites = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]?> _palettes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, PivotTable?> _pivots = [];
    private readonly object _gate = new();

    public OutfitRenderer(string clientFolder, Action<string> unreadable)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentNullException.ThrowIfNull(unreadable);
        _clientFolder = clientFolder;
        _unreadable = unreadable;
    }

    public bool HasBody(int characterType) => PathOf(BodyFile(characterType)) is not null;

    public byte[]? Palette(string file)
    {
        lock (_gate) return Cached(_palettes, file, path => File.ReadAllBytes(path) is { Length: 768 } bytes ? bytes : throw new InvalidDataException("A colour file has 768 bytes."));
    }

    public NriFile? Sprite(string file)
    {
        lock (_gate) return Cached(_sprites, file, path => NriFile.Parse(File.ReadAllBytes(path)));
    }

    public bool CanPlace(int characterType, uint pivotKey)
    {
        lock (_gate) return Pivots(characterType)?.Holds(pivotKey) ?? false;
    }

    public bool CanFitCape(int characterType, uint pivotKey)
    {
        lock (_gate) return Pivots(characterType)?.IsFitted(pivotKey) ?? false;
    }

    public IReadOnlyList<OutfitFrame> Render(OutfitLook look, OutfitAction action, int direction)
    {
        ArgumentNullException.ThrowIfNull(look);
        lock (_gate)
        {
            var body = Sprite(BodyFile(look.CharacterType));
            if (body is null) return [];
            var name = OutfitRules.AnimationName(action, direction);
            var index = -1;
            for (var at = 0; at < body.Animations.Count && index < 0; at++)
            {
                if (body.Animations[at].Name == name) index = at;
            }

            if (index < 0) return action == OutfitAction.Stand ? [] : Render(look, OutfitAction.Stand, direction);
            var palette = Dyed(body, look);
            var owners = PartOwners(look);
            var frames = new List<OutfitFrame>();
            for (var frame = 0; frame < body.Animations[index].Frames.Count; frame++) frames.Add(Draw(look, body, palette, owners, index, frame));
            return frames;
        }
    }

    public IReadOnlyList<OutfitView> Views(int characterType, uint pivotKey, int subType, NriFile sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        lock (_gate)
        {
            var best = new Dictionary<int, (int Cost, OutfitView View)>();
            if (Sprite(BodyFile(characterType)) is { } body && Pivots(characterType) is { } pivots)
            {
                for (var animation = 0; animation < body.Animations.Count; animation++)
                {
                    var name = body.Animations[animation].Name;
                    if (OutfitRules.TurnOf(name) is not { } degrees) continue;
                    var pose = OutfitRules.ActionOf(name) is { } action ? (int)action : OtherPose;
                    for (var frame = 0; frame < body.Animations[animation].Frames.Count; frame++)
                    {
                        var places = pivots.Match(pivotKey, subType, animation, frame);
                        for (var at = 0; at < places.Count; at++)
                        {
                            var place = places[at];
                            if (place.EquipAnimation >= sprite.Animations.Count || sprite.Animations[place.EquipAnimation].Frames is not { Count: > 0 } frames) continue;
                            foreach (var layer in frames[place.EquipFrame < frames.Count ? place.EquipFrame : 0].Layers)
                            {
                                var cost = pose * 100 + frame + at + (place.RotationDegrees != 0 ? 40 : 0) + (place.ScaleXPercent != 100 || place.ScaleYPercent != 100 ? 30 : 0) + (layer.FlippedHorizontally ? 20 : 0);
                                if (best.TryGetValue(layer.Image, out var known) && known.Cost <= cost) continue;
                                best[layer.Image] = (cost, new OutfitView(layer.Image, layer.FlippedHorizontally && degrees != -180 ? -degrees : degrees, place.BehindBody, animation, frame, layer, place));
                            }
                        }
                    }
                }
            }

            return Enumerable.Range(0, sprite.ImageCount).Select(image => best.TryGetValue(image, out var found) ? found.View : new OutfitView(image, null, false, -1, 0, null, null)).ToList();
        }
    }

    public ClientPicture? Around(OutfitLook look, OutfitView view, int width, int height, int margin, bool withBody)
    {
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(view);
        lock (_gate)
        {
            if (view.Place is not { ScaleXPercent: > 0, ScaleYPercent: > 0 } place || view.Layer is not { } layer || Sprite(BodyFile(look.CharacterType)) is not { } body) return null;
            var shown = Draw(look, body, withBody ? Dyed(body, look) : null, PartOwners(look), view.BodyAnimation, view.BodyFrame, withBody).Picture;
            var (wide, high) = (width + 2 * margin, height + 2 * margin);
            var pixels = new byte[wide * high * 4];
            var (sin, cos) = Math.SinCos(place.RotationDegrees * Math.PI / 180);
            for (var y = 0; y < high; y++)
            {
                for (var x = 0; x < wide; x++)
                {
                    var column = layer.FlippedHorizontally ? width - 1 - (x - margin) : x - margin;
                    var row = layer.FlippedVertically ? height - 1 - (y - margin) : y - margin;
                    var across = (layer.X + column + 0.5) * place.ScaleXPercent / 100;
                    var down = (layer.Y + row + 0.5) * place.ScaleYPercent / 100;
                    var left = (int)Math.Floor(FootX + place.X + across * cos - down * sin);
                    var top = (int)Math.Floor(FootY + place.Y + across * sin + down * cos);
                    if (left >= 0 && top >= 0 && left < CanvasWidth && top < CanvasHeight) Array.Copy(shown.Rgba, (top * CanvasWidth + left) * 4, pixels, (y * wide + x) * 4, 4);
                }
            }

            return new ClientPicture(wide, high, pixels);
        }
    }

    public static string BodyFile(int characterType) => $"data/character/{OutfitRules.BodyStem(characterType)}.nri";

    private OutfitFrame Draw(OutfitLook look, NriFile body, byte[]? palette, short[] owners, int animation, int frame, bool withBody = true)
    {
        var canvas = new byte[CanvasWidth * CanvasHeight * 4];
        var marks = new short[CanvasWidth * CanvasHeight];
        var bodyFrame = body.Animations[animation].Frames[frame];
        var hat = look.Pieces.FirstOrDefault(piece => piece.Type == OutfitRules.Hat);
        var earsHidden = hat is not null && OutfitRules.HidesEars(hat.HideMask, look.CharacterType);
        var pivots = Pivots(look.CharacterType);
        var layers = pivots is null
            ? []
            : look.Pieces
                .Where(piece => OutfitRules.SlotOf(piece.Type) >= 0 && !(earsHidden && piece.Type == OutfitRules.Ear) && (piece.EquipSprite is not null || piece.EquipFile.Trim().Length > 0))
                .OrderBy(piece => OutfitRules.SlotOf(piece.Type))
                .SelectMany(piece => pivots.Match(piece.PivotKey, piece.SubType, animation, frame).Select(place => (Piece: piece, Place: place)))
                .OrderBy(layer => layer.Place.Depth)
                .ToList();
        foreach (var (piece, place) in layers.Where(layer => layer.Place.BehindBody)) DrawPiece(canvas, marks, piece, place);
        foreach (var layer in withBody ? bodyFrame.Layers : [])
        {
            var picture = palette is null ? body.ReadImage(layer.Image) : body.ReadImage(layer.Image, palette);
            var indexes = body.ReadIndexes(layer.Image);
            Stamp(canvas, marks, picture, layer.X, layer.Y, 1, 1, 0, 0, 0, layer.FlippedHorizontally, layer.FlippedVertically, layer.Opacity, at => indexes is null ? NoOwner : owners[indexes[at]]);
        }

        foreach (var (piece, place) in layers.Where(layer => !layer.Place.BehindBody)) DrawPiece(canvas, marks, piece, place);
        return new OutfitFrame(new ClientPicture(CanvasWidth, CanvasHeight, canvas), Math.Max(20, bodyFrame.DelayMs), marks);
    }

    private void DrawPiece(byte[] canvas, short[] marks, OutfitPiece piece, PivotEntry place)
    {
        var sprite = piece.EquipSprite ?? Sprite(piece.EquipFile.Trim());
        if (sprite is null || place.EquipAnimation >= sprite.Animations.Count) return;
        var frames = sprite.Animations[place.EquipAnimation].Frames;
        if (frames.Count == 0) return;
        var owner = (short)(OutfitRules.SlotOf(piece.Type) + 1);
        foreach (var layer in frames[place.EquipFrame < frames.Count ? place.EquipFrame : 0].Layers)
        {
            if (layer.Image < 0 || layer.Image >= sprite.ImageCount) continue;
            Stamp(canvas, marks, sprite.ReadImage(layer.Image), layer.X, layer.Y, place.ScaleXPercent / 100.0, place.ScaleYPercent / 100.0, place.RotationDegrees, place.X, place.Y, layer.FlippedHorizontally, layer.FlippedVertically, layer.Opacity, _ => owner);
        }
    }

    private static void Stamp(byte[] canvas, short[] marks, ClientPicture picture, int layerX, int layerY, double scaleX, double scaleY, double degrees, int pivotX, int pivotY, bool flipX, bool flipY, int opacity, Func<int, short> ownerAt)
    {
        if (scaleX <= 0 || scaleY <= 0) return;
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        double left = layerX * scaleX, top = layerY * scaleY, right = left + picture.Width * scaleX, bottom = top + picture.Height * scaleY;
        var corners = new[] { (left, top), (right, top), (left, bottom), (right, bottom) }.Select(corner => (X: corner.Item1 * cos - corner.Item2 * sin, Y: corner.Item1 * sin + corner.Item2 * cos)).ToList();
        var originX = FootX + pivotX;
        var originY = FootY + pivotY;
        var firstX = Math.Max(0, (int)Math.Floor(originX + corners.Min(corner => corner.X)));
        var lastX = Math.Min(CanvasWidth - 1, (int)Math.Ceiling(originX + corners.Max(corner => corner.X)));
        var firstY = Math.Max(0, (int)Math.Floor(originY + corners.Min(corner => corner.Y)));
        var lastY = Math.Min(CanvasHeight - 1, (int)Math.Ceiling(originY + corners.Max(corner => corner.Y)));
        for (var y = firstY; y <= lastY; y++)
        {
            for (var x = firstX; x <= lastX; x++)
            {
                double dx = x + 0.5 - originX, dy = y + 0.5 - originY;
                var column = (int)Math.Floor((dx * cos + dy * sin - left) / scaleX);
                var row = (int)Math.Floor((dy * cos - dx * sin - top) / scaleY);
                if (column < 0 || row < 0 || column >= picture.Width || row >= picture.Height) continue;
                if (flipX) column = picture.Width - 1 - column;
                if (flipY) row = picture.Height - 1 - row;
                var source = row * picture.Width + column;
                var alpha = picture.Rgba[source * 4 + 3] * opacity / 255;
                if (alpha == 0) continue;
                var target = y * CanvasWidth + x;
                NriFile.BlendPixel(canvas, target * 4, picture.Rgba, source * 4, alpha);
                if (alpha >= OpaqueFrom) marks[target] = ownerAt(source);
            }
        }
    }

    private byte[]? Dyed(NriFile body, OutfitLook look)
    {
        if (body.Palette.IsEmpty) return null;
        var palette = body.Palette.ToArray();
        foreach (var piece in look.Pieces)
        {
            if (DyeRanges.Of(look.CharacterType, OutfitRules.PartOf(piece.Type)) is not { } range) continue;
            if ((piece.PartPalette ?? (piece.PartFile.Trim().Length == 0 ? null : Palette(piece.PartFile.Trim()))) is not { } part) continue;
            Array.Copy(part, range.First * 3, palette, range.First * 3, range.Length * 3);
        }

        if (look.Hair is >= 0 and < OutfitRules.HairColors && Palette($"data/part/{OutfitRules.BodyStem(look.CharacterType)}_{look.Hair.ToString(System.Globalization.CultureInfo.InvariantCulture)}.pal") is { } hair)
        {
            Array.Copy(hair, DyeRanges.Hair.First * 3, palette, DyeRanges.Hair.First * 3, DyeRanges.Hair.Length * 3);
        }

        return palette;
    }

    private static short[] PartOwners(OutfitLook look)
    {
        var owners = new short[256];
        foreach (var type in OutfitRules.DyedTypes.Append(OutfitRules.Socks))
        {
            if (DyeRanges.Of(look.CharacterType, OutfitRules.PartOf(type)) is not { } range) continue;
            for (var index = range.First; index <= range.Last; index++)
            {
                if (owners[index] == NoOwner || look.Pieces.Any(piece => piece.Type == type)) owners[index] = (short)(OutfitRules.SlotOf(type) + 1);
            }
        }

        return owners;
    }

    private PivotTable? Pivots(int characterType)
    {
        if (_pivots.TryGetValue(characterType, out var known)) return known;
        var stem = $"data/character/{OutfitRules.BodyStem(characterType)}";
        PivotTable? table = null;
        try
        {
            if (PathOf(stem + ".pvt") is { } placement)
            {
                table = new PivotTable();
                if (PathOf(stem + ".pvo") is { } older) table.Add(File.ReadAllBytes(older));
                table.Add(File.ReadAllBytes(placement));
                if (CapePlaces.BodyWithCapes(characterType) is { } other && Pivots(other) is { } places && Sprite(BodyFile(other)) is { } from && Sprite(BodyFile(characterType)) is { } to)
                {
                    foreach (var key in places.Keys.Where(key => !table.Knows(key)).ToList()) table.Place(key, CapePlaces.Fit(key, new PlacedBody(from, places), new PlacedBody(to, table)));
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _unreadable($"{stem}.pvt: {ex.Message}");
            table = null;
        }

        return _pivots[characterType] = table;
    }

    private string? PathOf(string file) => PatchedClient.Locate(ClientFiles.Combine(_clientFolder, file));

    private T? Cached<T>(Dictionary<string, T?> cache, string file, Func<string, T> read)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length == 0) return null;
        if (cache.TryGetValue(file, out var known)) return known;
        T? result = null;
        try
        {
            if (PathOf(file) is { } path) result = read(path);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _unreadable($"{file}: {ex.Message}");
        }

        return cache[file] = result;
    }
}
