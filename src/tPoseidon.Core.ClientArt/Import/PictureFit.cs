namespace tPoseidon.Core.ClientArt.Import;

public enum PictureNote
{
    NotMeasured,
    Empty,
    TooLarge,
    Trimmed,
    Shrunk,
    Enlarged,
    SemiTransparent,
    Colours16,
}

public sealed record PictureNoteLine(PictureNote Note, int First = 0, int Second = 0, int Third = 0, int Fourth = 0)
{
    public bool Blocks => Note is PictureNote.NotMeasured or PictureNote.Empty or PictureNote.TooLarge;
}

public sealed record PictureFitOptions
{
    public int SizeIndex { get; init; }

    public bool OtherBits { get; init; }

    public bool Enlarge { get; init; } = true;
}

public sealed record PictureFitResult(ClientPicture? Picture, int X, int Y, int Bits, int DelayMs, IReadOnlyList<PictureNoteLine> Notes)
{
    public bool Ready => Picture is not null && !Notes.Any(note => note.Blocks);
}

public static class PictureFit
{
    public const int OpaqueFrom = 128;
    private const int MaxSide = 4096;

    public static PictureFitResult Fit(ClientPicture source, PictureProfile profile, PictureFitOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(profile);
        options ??= new PictureFitOptions();
        if (!profile.IsMeasured)
        {
            return Refused(profile, PictureNote.NotMeasured);
        }

        var bits = options.OtherBits && profile.OtherBits is { } other ? other : profile.Bits;
        var notes = new List<PictureNoteLine>();
        var semi = source.Rgba.Where((_, index) => index % 4 == 3).Count(alpha => alpha is > 0 and < 255);
        var cut = Trim(source, out var border);
        if (cut is null)
        {
            return Refused(profile, PictureNote.Empty);
        }

        if (border)
        {
            notes.Add(new PictureNoteLine(PictureNote.Trimmed, source.Width, source.Height, cut.Width, cut.Height));
        }

        var size = profile.Sizes[Math.Clamp(options.SizeIndex, 0, profile.Sizes.Count - 1)];
        ClientPicture placed;
        int x;
        int y;
        if (profile.Layout == PictureLayout.Trimmed)
        {
            var scale = Math.Min(1.0, Math.Min((double)size.Width / cut.Width, (double)size.Height / cut.Height));
            var scaled = Scale(cut, scale);
            if (scaled.Width != cut.Width || scaled.Height != cut.Height)
            {
                notes.Add(new PictureNoteLine(PictureNote.Shrunk, cut.Width, cut.Height, scaled.Width, scaled.Height));
            }

            placed = scaled;
            x = (int)Math.Round(profile.OffsetX - placed.Width / 2.0, MidpointRounding.AwayFromZero);
            y = (int)Math.Round(profile.OffsetY - placed.Height / 2.0, MidpointRounding.AwayFromZero);
        }
        else
        {
            var scale = Math.Min((double)size.Width / cut.Width, (double)size.Height / cut.Height);
            if (scale > 1 && !options.Enlarge)
            {
                scale = 1;
            }

            var scaled = Scale(cut, scale);
            if (scaled.Width != cut.Width || scaled.Height != cut.Height)
            {
                notes.Add(new PictureNoteLine(scale < 1 ? PictureNote.Shrunk : PictureNote.Enlarged, cut.Width, cut.Height, scaled.Width, scaled.Height));
            }

            placed = Center(scaled, size.Width, size.Height);
            (x, y) = (profile.OffsetX, profile.OffsetY);
        }

        if (placed.Width > MaxSide || placed.Height > MaxSide)
        {
            return Refused(profile, PictureNote.TooLarge);
        }

        if (semi > 0)
        {
            notes.Add(new PictureNoteLine(PictureNote.SemiTransparent, semi));
        }

        if (bits == 16)
        {
            notes.Add(new PictureNoteLine(PictureNote.Colours16));
        }

        return new PictureFitResult(Finish(placed, bits), x, y, bits, profile.DelayMs, notes);
    }

    public static ClientPicture Finish(ClientPicture picture, int bits)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var pixels = new byte[picture.Rgba.Length];
        for (var at = 0; at < pixels.Length; at += 4)
        {
            if (picture.Rgba[at + 3] < OpaqueFrom)
            {
                continue;
            }

            var (red, green, blue) = (picture.Rgba[at], picture.Rgba[at + 1], picture.Rgba[at + 2]);
            if (bits == 16)
            {
                int r = red >> 3, g = green >> 3, b = blue >> 3;
                if (r == 31 && g == 0 && b == 31)
                {
                    b = 30;
                }

                (red, green, blue) = (Expand5(r), Expand5(g), Expand5(b));
            }
            else if (red == 255 && green == 0 && blue == 255)
            {
                blue = 254;
            }

            (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (red, green, blue, 255);
        }

        return new ClientPicture(picture.Width, picture.Height, pixels);
    }

    private static byte Expand5(int channel) => (byte)((channel << 3) | (channel >> 2));

    private static PictureFitResult Refused(PictureProfile profile, PictureNote note) => new(null, 0, 0, profile.Bits, profile.DelayMs, [new PictureNoteLine(note)]);

    private static ClientPicture? Trim(ClientPicture picture, out bool changed)
    {
        int left = picture.Width, top = picture.Height, right = -1, bottom = -1;
        for (var row = 0; row < picture.Height; row++)
        {
            for (var column = 0; column < picture.Width; column++)
            {
                if (picture.Rgba[(row * picture.Width + column) * 4 + 3] < OpaqueFrom)
                {
                    continue;
                }

                (left, right, top, bottom) = (Math.Min(left, column), Math.Max(right, column), Math.Min(top, row), Math.Max(bottom, row));
            }
        }

        changed = false;
        if (right < 0)
        {
            return null;
        }

        var (width, height) = (right - left + 1, bottom - top + 1);
        if (width == picture.Width && height == picture.Height)
        {
            return picture;
        }

        changed = true;
        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            Array.Copy(picture.Rgba, ((top + row) * picture.Width + left) * 4, pixels, row * width * 4, width * 4);
        }

        return new ClientPicture(width, height, pixels);
    }

    private static ClientPicture Center(ClientPicture picture, int width, int height)
    {
        if (picture.Width == width && picture.Height == height)
        {
            return picture;
        }

        var pixels = new byte[width * height * 4];
        var (left, top) = ((width - picture.Width) / 2, (height - picture.Height) / 2);
        for (var row = 0; row < picture.Height; row++)
        {
            Array.Copy(picture.Rgba, row * picture.Width * 4, pixels, ((top + row) * width + left) * 4, picture.Width * 4);
        }

        return new ClientPicture(width, height, pixels);
    }

    private static ClientPicture Scale(ClientPicture picture, double scale)
    {
        if (Math.Abs(scale - 1) < 1e-9)
        {
            return picture;
        }

        var width = Math.Max(1, (int)Math.Round(picture.Width * scale));
        var height = Math.Max(1, (int)Math.Round(picture.Height * scale));
        if (scale < 1)
        {
            return Average(picture, width, height);
        }

        var whole = Math.Round(scale);
        return Math.Abs(scale - whole) < 1e-9 ? Repeat(picture, (int)whole) : Smooth(picture, width, height);
    }

    private static ClientPicture Repeat(ClientPicture picture, int factor)
    {
        var (width, height) = (picture.Width * factor, picture.Height * factor);
        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                Array.Copy(picture.Rgba, ((row / factor) * picture.Width + column / factor) * 4, pixels, (row * width + column) * 4, 4);
            }
        }

        return new ClientPicture(width, height, pixels);
    }

    private static ClientPicture Average(ClientPicture picture, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        double stepX = (double)picture.Width / width, stepY = (double)picture.Height / height;
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                double red = 0, green = 0, blue = 0, alpha = 0, weight = 0;
                var (fromY, toY) = (row * stepY, (row + 1) * stepY);
                var (fromX, toX) = (column * stepX, (column + 1) * stepX);
                for (var sy = (int)fromY; sy < Math.Min(picture.Height, (int)Math.Ceiling(toY)); sy++)
                {
                    var wy = Math.Min(toY, sy + 1) - Math.Max(fromY, sy);
                    for (var sx = (int)fromX; sx < Math.Min(picture.Width, (int)Math.Ceiling(toX)); sx++)
                    {
                        var w = wy * (Math.Min(toX, sx + 1) - Math.Max(fromX, sx));
                        var at = (sy * picture.Width + sx) * 4;
                        var a = picture.Rgba[at + 3] / 255.0;
                        red += picture.Rgba[at] * a * w;
                        green += picture.Rgba[at + 1] * a * w;
                        blue += picture.Rgba[at + 2] * a * w;
                        alpha += a * w;
                        weight += w;
                    }
                }

                Store(pixels, (row * width + column) * 4, red, green, blue, alpha, weight);
            }
        }

        return new ClientPicture(width, height, pixels);
    }

    private static ClientPicture Smooth(ClientPicture picture, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        double stepX = (double)picture.Width / width, stepY = (double)picture.Height / height;
        for (var row = 0; row < height; row++)
        {
            var sourceY = Math.Clamp((row + 0.5) * stepY - 0.5, 0, picture.Height - 1);
            for (var column = 0; column < width; column++)
            {
                var sourceX = Math.Clamp((column + 0.5) * stepX - 0.5, 0, picture.Width - 1);
                int x0 = (int)sourceX, y0 = (int)sourceY;
                int x1 = Math.Min(picture.Width - 1, x0 + 1), y1 = Math.Min(picture.Height - 1, y0 + 1);
                double fx = sourceX - x0, fy = sourceY - y0;
                double red = 0, green = 0, blue = 0, alpha = 0;
                foreach (var (px, py, w) in new[] { (x0, y0, (1 - fx) * (1 - fy)), (x1, y0, fx * (1 - fy)), (x0, y1, (1 - fx) * fy), (x1, y1, fx * fy) })
                {
                    var at = (py * picture.Width + px) * 4;
                    var a = picture.Rgba[at + 3] / 255.0;
                    red += picture.Rgba[at] * a * w;
                    green += picture.Rgba[at + 1] * a * w;
                    blue += picture.Rgba[at + 2] * a * w;
                    alpha += a * w;
                }

                Store(pixels, (row * width + column) * 4, red, green, blue, alpha, 1);
            }
        }

        return new ClientPicture(width, height, pixels);
    }

    private static void Store(byte[] pixels, int at, double red, double green, double blue, double alpha, double weight)
    {
        if (alpha <= 0 || weight <= 0)
        {
            return;
        }

        pixels[at] = (byte)Math.Clamp(Math.Round(red / alpha), 0, 255);
        pixels[at + 1] = (byte)Math.Clamp(Math.Round(green / alpha), 0, 255);
        pixels[at + 2] = (byte)Math.Clamp(Math.Round(blue / alpha), 0, 255);
        pixels[at + 3] = (byte)Math.Clamp(Math.Round(alpha / weight * 255), 0, 255);
    }
}
