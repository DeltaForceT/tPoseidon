using SkiaSharp;

namespace tPoseidon.Core.Translator;

public enum ImagePaintStatus
{
    Painted,
    NoInk,
    TooLong,
    Outside,
}

public sealed record ImagePaintResult(ImagePaintStatus Status, float FontSize);

public static class ImageTextPainter
{
    public const int MinimumSize = 8;
    public const int MaximumSize = 30;
    private const int FringeThreshold = 20;
    private const float HeightRatio = 0.88f;

    public static ImagePaintResult Paint(byte[] rgba, int width, int height, ImageTextEntry entry, string text, ImageTextFonts fonts)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(fonts);
        var x0 = entry.X;
        var y0 = entry.Y;
        var x1 = entry.X + entry.Width - 1;
        var y1 = entry.Y + entry.Height - 1;
        if (x0 < 0 || y0 < 0 || x1 >= width || y1 >= height || entry.Width < 4 || entry.Height < 3)
        {
            return new ImagePaintResult(ImagePaintStatus.Outside, 0);
        }

        var original = (byte[])rgba.Clone();
        int inkLeft = int.MaxValue, inkRight = -1, inkTop = int.MaxValue, inkBottom = -1;
        if (entry.Background is ImageTextBackground.Surround or ImageTextBackground.Clear)
        {
            if (entry.Background == ImageTextBackground.Clear)
            {
                ClearBox(rgba, width, entry);
            }
            else
            {
                FillSurround(rgba, width, entry);
            }

            inkLeft = x0 + 1;
            inkRight = x1 - 1;
            inkTop = y0 + 1;
            inkBottom = y1 - 1;
        }
        else
        {
            var palette = entry.Background == ImageTextBackground.Diagonal ? Palette(rgba, width, entry) : [];
            var ink = new bool[entry.Width * entry.Height];
            var distance = new int[entry.Width * entry.Height];
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0 + 1; x < x1; x++)
                {
                    var d = entry.Background == ImageTextBackground.Diagonal ? PaletteDistance(rgba, width, x, y, palette) : Distance(rgba, width, x, y, x0, x1, entry.Background);
                    distance[(y - y0) * entry.Width + x - x0] = d;
                    if (d <= entry.Threshold)
                    {
                        continue;
                    }

                    ink[(y - y0) * entry.Width + x - x0] = true;
                    inkLeft = Math.Min(inkLeft, x);
                    inkRight = Math.Max(inkRight, x);
                    inkTop = Math.Min(inkTop, y);
                    inkBottom = Math.Max(inkBottom, y);
                }
            }

            if (inkRight < 0)
            {
                return new ImagePaintResult(ImagePaintStatus.NoInk, 0);
            }

            var erase = (bool[])ink.Clone();
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0 + 1; x < x1; x++)
                {
                    if (ink[(y - y0) * entry.Width + x - x0] || distance[(y - y0) * entry.Width + x - x0] <= FringeThreshold)
                    {
                        continue;
                    }

                    for (var dy = -1; dy <= 1 && !erase[(y - y0) * entry.Width + x - x0]; dy++)
                    {
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            var nx = x + dx;
                            var ny = y + dy;
                            if (nx > x0 && nx < x1 && ny >= y0 && ny <= y1 && ink[(ny - y0) * entry.Width + nx - x0])
                            {
                                erase[(y - y0) * entry.Width + x - x0] = true;
                                break;
                            }
                        }
                    }
                }
            }

            Erase(rgba, width, entry, erase);
        }

        if (entry.Twin is not null && string.Equals(text, entry.Twin, StringComparison.OrdinalIgnoreCase))
        {
            return new ImagePaintResult(ImagePaintStatus.Painted, 0);
        }

        if (entry.Wrap)
        {
            return PaintWrapped(rgba, width, original, entry, text, fonts);
        }

        var outlinePad = entry.Outline is null ? 0 : 1;
        var inkHeight = inkBottom - inkTop + 1;
        var centreX = (inkLeft + inkRight + 1) / 2f;
        var centreY = (inkTop + inkBottom + 1) / 2f;
        var room = entry.Align switch
        {
            ImageTextAlign.Left => x1 - inkLeft - entry.Inset,
            ImageTextAlign.Right => inkRight - x0 - entry.Inset,
            _ => 2 * Math.Min(centreX - (x0 + 1), x1 - centreX),
        } - 2 * outlinePad;
        var least = entry.Min > 0 ? entry.Min : MinimumSize;
        var size = entry.Size > 0 ? Math.Clamp(entry.Size, least, MaximumSize) : Math.Clamp((float)Math.Round(inkHeight * HeightRatio), least, MaximumSize);
        while (size > least && fonts.Measure(text, size) > room)
        {
            size--;
        }

        var advance = fonts.Measure(text, size);
        if (advance > room)
        {
            Array.Copy(original, rgba, original.Length);
            return new ImagePaintResult(ImagePaintStatus.TooLong, size);
        }

        var left = entry.Align switch
        {
            ImageTextAlign.Left => inkLeft + entry.Inset + outlinePad,
            ImageTextAlign.Right => inkRight + 1 - entry.Inset - outlinePad - advance,
            _ => centreX - advance / 2f,
        };
        var baseline = centreY + fonts.CapHeight(size) / 2f;
        Draw(rgba, width, entry, [(text, left, baseline)], fonts, size);
        return new ImagePaintResult(ImagePaintStatus.Painted, size);
    }

    private static void ClearBox(byte[] rgba, int width, ImageTextEntry entry)
    {
        for (var y = entry.Y; y < entry.Y + entry.Height; y++)
        {
            Array.Clear(rgba, (y * width + entry.X) * 4, entry.Width * 4);
        }
    }

    private static void FillSurround(byte[] rgba, int width, ImageTextEntry entry)
    {
        var w = entry.Width;
        var h = entry.Height;
        var plane = new float[3][];
        for (var c = 0; c < 3; c++)
        {
            plane[c] = new float[w * h];
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var at = ((entry.Y + y) * width + entry.X + x) * 4 + c;
                    plane[c][y * w + x] = rgba[at];
                }
            }
        }

        for (var c = 0; c < 3; c++)
        {
            var p = plane[c];
            for (var y = 1; y < h - 1; y++)
            {
                var v = y / (float)(h - 1);
                for (var x = 1; x < w - 1; x++)
                {
                    var u = x / (float)(w - 1);
                    var horizontal = p[y * w] + (p[y * w + w - 1] - p[y * w]) * u;
                    var vertical = p[x] + (p[(h - 1) * w + x] - p[x]) * v;
                    p[y * w + x] = (horizontal + vertical) / 2f;
                }
            }

            var rounds = Math.Max(w, h) * 3;
            for (var round = 0; round < rounds; round++)
            {
                for (var y = 1; y < h - 1; y++)
                {
                    for (var x = 1; x < w - 1; x++)
                    {
                        var average = (p[(y - 1) * w + x] + p[(y + 1) * w + x] + p[y * w + x - 1] + p[y * w + x + 1]) / 4f;
                        p[y * w + x] += (average - p[y * w + x]) * 1.6f;
                    }
                }
            }
        }

        for (var y = 1; y < h - 1; y++)
        {
            for (var x = 1; x < w - 1; x++)
            {
                var at = ((entry.Y + y) * width + entry.X + x) * 4;
                for (var c = 0; c < 3; c++)
                {
                    rgba[at + c] = (byte)Math.Clamp((int)Math.Round(plane[c][y * w + x]), 0, 255);
                }

                rgba[at + 3] = 255;
            }
        }
    }

    private static ImagePaintResult PaintWrapped(byte[] rgba, int width, byte[] original, ImageTextEntry entry, string text, ImageTextFonts fonts)
    {
        var pad = entry.Outline is null ? 0 : 1;
        var room = entry.Width - 2 - 2 * entry.Inset - 2 * pad;
        var height = entry.Height - 2;
        var least = entry.Min > 0 ? entry.Min : MinimumSize;
        var top = entry.Size > 0 ? Math.Clamp(entry.Size, least, MaximumSize) : MaximumSize;
        for (var size = top; size >= least; size--)
        {
            var lines = Layout(text, size, room, fonts);
            if (lines is null)
            {
                continue;
            }

            var leading = (float)Math.Round(size * 1.2f);
            var cap = fonts.CapHeight(size);
            var block = (lines.Count - 1) * leading + cap;
            if (block > height)
            {
                continue;
            }

            var first = entry.Y + 1 + (entry.Top ? 0f : (height - block) / 2f) + cap;
            var placed = new List<(string Text, float Left, float Baseline)>();
            for (var i = 0; i < lines.Count; i++)
            {
                var advance = fonts.Measure(lines[i], size);
                var left = entry.Align switch
                {
                    ImageTextAlign.Left => entry.X + 1 + entry.Inset + pad,
                    ImageTextAlign.Right => entry.X + entry.Width - 1 - entry.Inset - pad - advance,
                    _ => entry.X + (entry.Width - advance) / 2f,
                };
                placed.Add((lines[i], left, first + i * leading));
            }

            Draw(rgba, width, entry, placed, fonts, size);
            return new ImagePaintResult(ImagePaintStatus.Painted, size);
        }

        Array.Copy(original, rgba, original.Length);
        return new ImagePaintResult(ImagePaintStatus.TooLong, least);
    }

    private const string NoLineStart = ".,:;!?)]}%\u3001\u3002\uFF0C\uFF0E\uFF01\uFF1F\uFF09\u300D\u300F\u3011\u30FC\u2019\u201D";

    private static List<string>? Layout(string text, float size, float room, ImageTextFonts fonts)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var tokens = new List<(string Text, bool Space)>();
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var space = tokens.Count > 0;
                var current = new System.Text.StringBuilder();
                foreach (var rune in word.EnumerateRunes())
                {
                    var wide = rune.Value >= 0x2E80 && !NoLineStart.Contains(rune.ToString(), StringComparison.Ordinal);
                    if (wide)
                    {
                        if (current.Length > 0)
                        {
                            tokens.Add((current.ToString(), space));
                            current.Clear();
                            space = false;
                        }

                        tokens.Add((rune.ToString(), space));
                        space = false;
                    }
                    else
                    {
                        current.Append(rune.ToString());
                    }
                }

                if (current.Length > 0)
                {
                    tokens.Add((current.ToString(), space));
                }
            }

            var line = string.Empty;
            foreach (var (token, space) in tokens)
            {
                var candidate = line.Length == 0 ? token : line + (space ? " " : string.Empty) + token;
                if (fonts.Measure(candidate, size) <= room)
                {
                    line = candidate;
                    continue;
                }

                if (line.Length > 0)
                {
                    lines.Add(line);
                }

                if (fonts.Measure(token, size) > room)
                {
                    return null;
                }

                line = token;
            }

            lines.Add(line);
        }

        return lines;
    }

    private static List<(int R, int G, int B)> Palette(byte[] rgba, int width, ImageTextEntry entry)
    {
        var colours = new HashSet<(int, int, int)>();
        foreach (var x in new[] { entry.X, entry.X + entry.Width - 1 })
        {
            for (var y = entry.Y; y < entry.Y + entry.Height; y++)
            {
                var at = (y * width + x) * 4;
                if (rgba[at + 3] != 0)
                {
                    colours.Add((rgba[at], rgba[at + 1], rgba[at + 2]));
                }
            }
        }

        return [.. colours];
    }

    private static int PaletteDistance(byte[] rgba, int width, int x, int y, List<(int R, int G, int B)> palette)
    {
        var at = (y * width + x) * 4;
        if (rgba[at + 3] == 0)
        {
            return 0;
        }

        var best = int.MaxValue;
        foreach (var (r, g, b) in palette)
        {
            best = Math.Min(best, Math.Abs(rgba[at] - r) + Math.Abs(rgba[at + 1] - g) + Math.Abs(rgba[at + 2] - b));
        }

        return best;
    }

    private static int Distance(byte[] rgba, int width, int x, int y, int x0, int x1, ImageTextBackground background)
    {
        var at = (y * width + x) * 4;
        var left = (y * width + x0) * 4;
        var right = (y * width + x1) * 4;
        if (rgba[at + 3] == 0)
        {
            return 0;
        }

        var t = background switch { ImageTextBackground.Left => 0f, ImageTextBackground.Right => 1f, _ => (x - x0) / (float)(x1 - x0) };
        var sum = 0;
        for (var c = 0; c < 3; c++)
        {
            var expected = rgba[left + c] + (rgba[right + c] - rgba[left + c]) * t;
            sum += (int)Math.Abs(rgba[at + c] - expected);
        }

        return sum;
    }

    private static void Erase(byte[] rgba, int width, ImageTextEntry entry, bool[] erase)
    {
        var x0 = entry.X;
        var x1 = entry.X + entry.Width - 1;
        for (var y = entry.Y; y < entry.Y + entry.Height; y++)
        {
            for (var x = x0 + 1; x < x1; x++)
            {
                if (!erase[(y - entry.Y) * entry.Width + x - x0])
                {
                    continue;
                }

                if (entry.Background == ImageTextBackground.Diagonal)
                {
                    EraseDiagonal(rgba, width, entry, erase, x, y);
                    continue;
                }

                var l = x - 1;
                while (l > x0 && erase[(y - entry.Y) * entry.Width + l - x0])
                {
                    l--;
                }

                var r = x + 1;
                while (r < x1 && erase[(y - entry.Y) * entry.Width + r - x0])
                {
                    r++;
                }

                var t = entry.Background switch { ImageTextBackground.Left => 0f, ImageTextBackground.Right => 1f, _ => (x - l) / (float)(r - l) };
                if (entry.Background != ImageTextBackground.Blend)
                {
                    var source = ((y * width) + (entry.Background == ImageTextBackground.Left ? x0 : x1)) * 4;
                    for (var c = 0; c < 3; c++)
                    {
                        rgba[(y * width + x) * 4 + c] = rgba[source + c];
                    }

                    rgba[(y * width + x) * 4 + 3] = 255;
                    continue;
                }

                var at = (y * width + x) * 4;
                var a = (y * width + l) * 4;
                var b = (y * width + r) * 4;
                for (var c = 0; c < 3; c++)
                {
                    rgba[at + c] = (byte)Math.Round(rgba[a + c] + (rgba[b + c] - rgba[a + c]) * t);
                }

                rgba[at + 3] = 255;
            }
        }
    }

    private static void EraseDiagonal(byte[] rgba, int width, ImageTextEntry entry, bool[] erase, int x, int y)
    {
        var x0 = entry.X;
        var x1 = entry.X + entry.Width - 1;
        var y0 = entry.Y;
        var y1 = entry.Y + entry.Height - 1;
        for (var step = 1; step < entry.Width + entry.Height; step++)
        {
            foreach (var sign in new[] { 1, -1 })
            {
                var sx = x + sign * step;
                var sy = y - sign * step;
                if (sx < x0 || sx > x1 || sy < y0 || sy > y1 || erase[(sy - y0) * entry.Width + sx - x0] && sx > x0 && sx < x1)
                {
                    continue;
                }

                var from = (sy * width + sx) * 4;
                var to = (y * width + x) * 4;
                for (var c = 0; c < 3; c++)
                {
                    rgba[to + c] = rgba[from + c];
                }

                rgba[to + 3] = 255;
                return;
            }
        }
    }

    private static void Draw(byte[] rgba, int width, ImageTextEntry entry, IReadOnlyList<(string Text, float Left, float Baseline)> lines, ImageTextFonts fonts, float size)
    {
        var w = entry.Width;
        var h = entry.Height;
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Alpha8, SKAlphaType.Premul));
        var fill = Coverage(surface, lines, fonts, size, entry.X, entry.Y, 0, 0);
        if (entry.Outline is { } edge)
        {
            var ring = new float[w * h];
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                    {
                        continue;
                    }

                    var shifted = Coverage(surface, lines, fonts, size, entry.X, entry.Y, dx, dy);
                    for (var i = 0; i < ring.Length; i++)
                    {
                        ring[i] = Math.Max(ring[i], shifted[i]);
                    }
                }
            }

            Blend(rgba, width, entry, ring, edge);
        }

        Blend(rgba, width, entry, fill, entry.Fill);
    }

    private static float[] Coverage(SKSurface surface, IReadOnlyList<(string Text, float Left, float Baseline)> lines, ImageTextFonts fonts, float size, int originX, int originY, int shiftX, int shiftY)
    {
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        foreach (var line in lines)
        {
            var x = line.Left - originX + shiftX;
            foreach (var (part, face) in fonts.Split(line.Text))
            {
                using var font = ImageTextFonts.Make(face, size);
                canvas.DrawText(part, x, line.Baseline - originY + shiftY, font, paint);
                x += font.MeasureText(face.GetGlyphs(part));
            }
        }

        using var pixmap = surface.PeekPixels();
        var bytes = pixmap.GetPixelSpan();
        var coverage = new float[pixmap.Width * pixmap.Height];
        for (var y = 0; y < pixmap.Height; y++)
        {
            for (var xx = 0; xx < pixmap.Width; xx++)
            {
                coverage[y * pixmap.Width + xx] = bytes[y * pixmap.RowBytes + xx] / 255f;
            }
        }

        return coverage;
    }

    private static void Blend(byte[] rgba, int width, ImageTextEntry entry, float[] coverage, uint colour)
    {
        var red = (int)((colour >> 16) & 255);
        var green = (int)((colour >> 8) & 255);
        var blue = (int)(colour & 255);
        for (var y = 0; y < entry.Height; y++)
        {
            for (var x = 0; x < entry.Width; x++)
            {
                var a = Math.Min(1f, coverage[y * entry.Width + x] * 1.15f);
                if (a <= 0.02f)
                {
                    continue;
                }

                var at = ((entry.Y + y) * width + entry.X + x) * 4;
                if (rgba[at + 3] == 0)
                {
                    if (a < 0.5f)
                    {
                        continue;
                    }

                    rgba[at] = (byte)red;
                    rgba[at + 1] = (byte)green;
                    rgba[at + 2] = (byte)blue;
                    rgba[at + 3] = 255;
                    continue;
                }

                rgba[at] = (byte)Math.Round(rgba[at] + (red - rgba[at]) * a);
                rgba[at + 1] = (byte)Math.Round(rgba[at + 1] + (green - rgba[at + 1]) * a);
                rgba[at + 2] = (byte)Math.Round(rgba[at + 2] + (blue - rgba[at + 2]) * a);
                rgba[at + 3] = 255;
            }
        }
    }
}
