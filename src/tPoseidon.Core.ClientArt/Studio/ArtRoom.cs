namespace tPoseidon.Core.ClientArt.Studio;

public static class ArtRoom
{
    public const int Room = 24;
    public const int SmallestSide = 120;

    public static bool CanOpen(NriFile? sprite) =>
        sprite is not null && Used(sprite.Animations, sprite.ImageCount) is { Count: > 0 and <= FashionSheet.MaxPictures } used && used.TrueForAll(image => sprite.ReadImage(image) is { Width: <= FashionSheet.MaxCell, Height: <= FashionSheet.MaxCell });

    public static FashionArt Open(NriFile sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        var used = Used(sprite.Animations, sprite.ImageCount);
        var places = used.Select((image, index) => (image, index)).ToDictionary(item => item.image, item => item.index);
        var animations = Renumber(sprite.Animations, layer => places.TryGetValue(layer.Image, out var index) ? layer with { Image = index } : null);
        return Open(new FashionArt(used.Select(sprite.ReadImage).ToList(), animations));
    }

    public static FashionArt Open(FashionArt art) => Reframe(art, picture =>
    {
        var (left, top, width, height) = Bounds(picture);
        var across = Math.Max(Room, (SmallestSide - width + 1) / 2);
        var down = Math.Max(Room, (SmallestSide - height + 1) / 2);
        return (left - across, top - down, width + 2 * across, height + 2 * down);
    });

    public static FashionArt Trim(FashionArt art) => Reframe(art, Bounds);

    public static ClientPicture Crop(ClientPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Cut(picture, Bounds(picture));
    }

    public static NriFile Sprite(FashionArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        return NriFile.Parse(NriWriter.Write(art.Pictures, art.Animations));
    }

    internal static DrawingArea? Filled(ClientPicture picture)
    {
        if (picture.IsBlank) return null;
        var (left, top, width, height) = Bounds(picture);
        return new DrawingArea(left, top, width, height);
    }

    private static FashionArt Reframe(FashionArt art, Func<ClientPicture, (int Left, int Top, int Width, int Height)> frame)
    {
        ArgumentNullException.ThrowIfNull(art);
        var frames = art.Pictures.Select(frame).ToList();
        var pictures = art.Pictures.Select((picture, index) => Cut(picture, frames[index])).ToList();
        var animations = Renumber(art.Animations, layer =>
        {
            var picture = art.Pictures[layer.Image];
            var (left, top, width, height) = frames[layer.Image];
            return layer with
            {
                X = layer.X + (layer.FlippedHorizontally ? picture.Width - left - width : left),
                Y = layer.Y + (layer.FlippedVertically ? picture.Height - top - height : top),
            };
        });
        return new FashionArt(pictures, animations);
    }

    private static List<NriAnimation> Renumber(IReadOnlyList<NriAnimation> animations, Func<NriLayer, NriLayer?> change) =>
        animations.Select(animation => animation with { Frames = animation.Frames.Select(frame => frame with { Layers = frame.Layers.Select(change).OfType<NriLayer>().ToList() }).ToList() }).ToList();

    private static ClientPicture Cut(ClientPicture picture, (int Left, int Top, int Width, int Height) frame)
    {
        var pixels = new byte[frame.Width * frame.Height * 4];
        var from = Math.Max(0, frame.Left);
        var to = Math.Min(picture.Width, frame.Left + frame.Width);
        for (var row = Math.Max(0, frame.Top); row < Math.Min(picture.Height, frame.Top + frame.Height) && to > from; row++)
        {
            Array.Copy(picture.Rgba, (row * picture.Width + from) * 4, pixels, ((row - frame.Top) * frame.Width + from - frame.Left) * 4, (to - from) * 4);
        }

        return new ClientPicture(frame.Width, frame.Height, pixels);
    }

    private static (int Left, int Top, int Width, int Height) Bounds(ClientPicture picture)
    {
        int left = picture.Width, top = picture.Height, right = -1, bottom = -1;
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                if (picture.Rgba[(y * picture.Width + x) * 4 + 3] == 0) continue;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
            }
        }

        return right < 0 ? (picture.Width / 2, picture.Height / 2, 1, 1) : (left, top, right - left + 1, bottom - top + 1);
    }

    private static List<int> Used(IReadOnlyList<NriAnimation> animations, int count) =>
        animations.SelectMany(animation => animation.Frames).SelectMany(frame => frame.Layers).Select(layer => layer.Image).Where(image => image >= 0 && image < count).Distinct().Order().ToList();
}
