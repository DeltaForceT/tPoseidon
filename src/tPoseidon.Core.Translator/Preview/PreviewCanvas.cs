using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.Translator.Preview;

public sealed class PreviewCanvas
{
    private readonly byte[] _rgba;

    public PreviewCanvas(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        Width = width;
        Height = height;
        _rgba = new byte[checked(width * height * 4)];
    }

    public int Width { get; }

    public int Height { get; }

    public ClientPicture ToPicture() => new(Width, Height, (byte[])_rgba.Clone());

    public byte[] Pixel(int x, int y) => [_rgba[(y * Width + x) * 4], _rgba[(y * Width + x) * 4 + 1], _rgba[(y * Width + x) * 4 + 2], _rgba[(y * Width + x) * 4 + 3]];

    public void Fill(int x, int y, int width, int height, uint argb)
    {
        for (var row = Math.Max(0, y); row < Math.Min(Height, y + height); row++)
        {
            for (var column = Math.Max(0, x); column < Math.Min(Width, x + width); column++)
            {
                Over(column, row, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));
            }
        }
    }

    public void Blit(ClientPicture picture, int x, int y, int alpha = 255)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Stretch(picture, x, y, picture.Width, picture.Height, alpha);
    }

    public void Stretch(ClientPicture picture, int x, int y, int width, int height, int alpha = 255)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        for (var row = 0; row < height; row++)
        {
            var target = y + row;
            if (target < 0 || target >= Height)
            {
                continue;
            }

            var sourceRow = Math.Min(picture.Height - 1, row * picture.Height / height);
            for (var column = 0; column < width; column++)
            {
                var targetX = x + column;
                if (targetX < 0 || targetX >= Width)
                {
                    continue;
                }

                var source = (sourceRow * picture.Width + Math.Min(picture.Width - 1, column * picture.Width / width)) * 4;
                var opacity = picture.Rgba[source + 3] * alpha / 255;
                if (opacity > 0)
                {
                    Over(targetX, target, picture.Rgba[source], picture.Rgba[source + 1], picture.Rgba[source + 2], opacity);
                }
            }
        }
    }

    public void Nine(IReadOnlyList<ClientPicture> pieces, int x, int y, int width, int height, int alpha = 255)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        if (pieces.Count < 9)
        {
            throw new ArgumentException("A nine-piece frame needs nine pieces.", nameof(pieces));
        }

        var left = pieces[0].Width;
        var right = pieces[2].Width;
        var top = pieces[0].Height;
        var bottom = pieces[6].Height;
        var middleWidth = Math.Max(0, width - left - right);
        var middleHeight = Math.Max(0, height - top - bottom);
        int[] columns = [x, x + left, x + left + middleWidth];
        int[] widths = [left, middleWidth, right];
        int[] rows = [y, y + top, y + top + middleHeight];
        int[] heights = [top, middleHeight, bottom];
        for (var index = 0; index < 9; index++)
        {
            Stretch(pieces[index], columns[index % 3], rows[index / 3], widths[index % 3], heights[index / 3], alpha);
        }
    }

    public void Bar(IReadOnlyList<ClientPicture> pieces, int x, int y, int width)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        if (pieces.Count < 3)
        {
            throw new ArgumentException("A bar needs three pieces.", nameof(pieces));
        }

        var middle = Math.Max(0, width - pieces[0].Width - pieces[2].Width);
        Stretch(pieces[0], x, y, pieces[0].Width, pieces[0].Height);
        Stretch(pieces[1], x + pieces[0].Width, y, middle, pieces[1].Height);
        Stretch(pieces[2], x + pieces[0].Width + middle, y, pieces[2].Width, pieces[2].Height);
    }

    public void Text(TextMask mask, int x, int y, uint argb, uint? shadow = null)
    {
        ArgumentNullException.ThrowIfNull(mask);
        if (shadow is { } dark)
        {
            Paint(mask, x + 1, y + 1, dark);
        }

        Paint(mask, x, y, argb);
    }

    private void Paint(TextMask mask, int x, int y, uint argb)
    {
        for (var row = 0; row < mask.Height; row++)
        {
            for (var column = 0; column < mask.Width; column++)
            {
                if (mask.Pixels[row * mask.Width + column] != 0 && x + column >= 0 && x + column < Width && y + row >= 0 && y + row < Height)
                {
                    Over(x + column, y + row, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, 255);
                }
            }
        }
    }

    private void Over(int x, int y, int red, int green, int blue, int alpha)
    {
        var at = (y * Width + x) * 4;
        var below = _rgba[at + 3];
        var outAlpha = alpha + below * (255 - alpha) / 255;
        if (outAlpha == 0)
        {
            return;
        }

        _rgba[at] = (byte)((red * alpha + _rgba[at] * below * (255 - alpha) / 255) / outAlpha);
        _rgba[at + 1] = (byte)((green * alpha + _rgba[at + 1] * below * (255 - alpha) / 255) / outAlpha);
        _rgba[at + 2] = (byte)((blue * alpha + _rgba[at + 2] * below * (255 - alpha) / 255) / outAlpha);
        _rgba[at + 3] = (byte)outAlpha;
    }
}
