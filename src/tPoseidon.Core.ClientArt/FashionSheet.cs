namespace tPoseidon.Core.ClientArt;

public sealed record FashionArt(IReadOnlyList<ClientPicture> Pictures, IReadOnlyList<NriAnimation> Animations);

public static class FashionSheet
{
    public const int Margin = 12;
    public const int MaxPictures = 128;
    public const int MaxCell = 256;
    private const int MaxWidth = 1024;
    private const int Line = 1;

    public static bool CanExport(NriFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Animations.Count == 0) return false;
        var used = Used(file);
        if (used.Count is 0 or > MaxPictures) return false;
        var (width, height) = Cell(file, used);
        return width <= MaxCell && height <= MaxCell;
    }

    public static ClientPicture Export(NriFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var used = Used(file);
        var (cellWidth, cellHeight) = Cell(file, used);
        var columns = Columns(used.Count, cellWidth);
        var rows = (used.Count + columns - 1) / columns;
        var width = columns * (cellWidth + Line) + Line;
        var height = rows * (cellHeight + Line) + Line;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (x % (cellWidth + Line) != 0 && y % (cellHeight + Line) != 0) continue;
                var at = (y * width + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (0, 200, 255, 255);
            }
        }

        for (var index = 0; index < used.Count; index++)
        {
            var picture = file.ReadImage(used[index]);
            var (left, top) = Place(index, columns, cellWidth, cellHeight);
            for (var row = 0; row < picture.Height; row++) Array.Copy(picture.Rgba, row * picture.Width * 4, pixels, ((top + Margin + row) * width + left + Margin) * 4, picture.Width * 4);
        }

        return new ClientPicture(width, height, pixels);
    }

    public static FashionArt? Import(NriFile file, ClientPicture sheet)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(sheet);
        var used = Used(file);
        var (cellWidth, cellHeight) = Cell(file, used);
        var columns = Columns(used.Count, cellWidth);
        var rows = (used.Count + columns - 1) / columns;
        if (sheet.Width != columns * (cellWidth + Line) + Line || sheet.Height != rows * (cellHeight + Line) + Line) return null;
        var pictures = new List<ClientPicture>();
        var sizes = new List<(int Width, int Height)>();
        for (var index = 0; index < used.Count; index++)
        {
            var (left, top) = Place(index, columns, cellWidth, cellHeight);
            var before = file.ReadImage(used[index]);
            var pixels = new byte[cellWidth * cellHeight * 4];
            for (var row = 0; row < cellHeight; row++) Array.Copy(sheet.Rgba, ((top + row) * sheet.Width + left) * 4, pixels, row * cellWidth * 4, cellWidth * 4);
            pictures.Add(new ClientPicture(cellWidth, cellHeight, pixels));
            sizes.Add((before.Width, before.Height));
        }

        if (pictures.TrueForAll(picture => picture.IsBlank)) return null;
        var places = used.Select((image, index) => (image, index)).ToDictionary(item => item.image, item => item.index);
        var animations = file.Animations.Select(animation => animation with
        {
            Frames = animation.Frames.Select(frame => frame with { Layers = frame.Layers.Select(layer => Moved(layer)).ToList() }).ToList(),
        }).ToList();
        return new FashionArt(pictures, animations);

        NriLayer Moved(NriLayer layer)
        {
            var index = places[layer.Image];
            var (width, height) = sizes[index];
            return layer with
            {
                Image = index,
                X = layer.X - (layer.FlippedHorizontally ? cellWidth - Margin - width : Margin),
                Y = layer.Y - (layer.FlippedVertically ? cellHeight - Margin - height : Margin),
            };
        }
    }

    public static ClientPicture Icon(FashionArt art, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(art);
        var picture = art.Pictures.First(item => !item.IsBlank);
        int left = picture.Width, top = picture.Height, right = -1, bottom = -1;
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                if (picture.Rgba[(y * picture.Width + x) * 4 + 3] < 128) continue;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
            }
        }

        var pixels = new byte[width * height * 4];
        if (right < 0) return new ClientPicture(width, height, pixels);
        var (wide, high) = (right - left + 1, bottom - top + 1);
        var scale = Math.Min(1.0, Math.Min((double)width / wide, (double)height / high));
        var (shownWidth, shownHeight) = (Math.Max(1, (int)(wide * scale)), Math.Max(1, (int)(high * scale)));
        var (offsetX, offsetY) = ((width - shownWidth) / 2, (height - shownHeight) / 2);
        for (var y = 0; y < shownHeight; y++)
        {
            for (var x = 0; x < shownWidth; x++)
            {
                var source = ((top + Math.Min(high - 1, (int)((y + 0.5) / scale))) * picture.Width + left + Math.Min(wide - 1, (int)((x + 0.5) / scale))) * 4;
                Array.Copy(picture.Rgba, source, pixels, ((y + offsetY) * width + x + offsetX) * 4, 4);
            }
        }

        return new ClientPicture(width, height, pixels);
    }

    private static List<int> Used(NriFile file) =>
        file.Animations.SelectMany(animation => animation.Frames).SelectMany(frame => frame.Layers).Select(layer => layer.Image).Where(image => image >= 0 && image < file.ImageCount).Distinct().Order().ToList();

    private static (int Width, int Height) Cell(NriFile file, List<int> used)
    {
        var pictures = used.Select(file.ReadImage).ToList();
        return (pictures.Max(picture => picture.Width) + 2 * Margin, pictures.Max(picture => picture.Height) + 2 * Margin);
    }

    private static int Columns(int count, int cellWidth) => Math.Clamp((MaxWidth - Line) / (cellWidth + Line), 1, count);

    private static (int Left, int Top) Place(int index, int columns, int cellWidth, int cellHeight) =>
        (index % columns * (cellWidth + Line) + Line, index / columns * (cellHeight + Line) + Line);
}
