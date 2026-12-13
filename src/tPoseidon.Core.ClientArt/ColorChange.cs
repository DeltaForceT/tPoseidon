using System.Globalization;

namespace tPoseidon.Core.ClientArt;

public readonly record struct Rgb(byte Red, byte Green, byte Blue)
{
    public double Luminance => 0.299 * Red + 0.587 * Green + 0.114 * Blue;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"#{Red:X2}{Green:X2}{Blue:X2}");

    public static bool TryParse(string? text, out Rgb color)
    {
        color = default;
        if (text is null || text.Length != 7 || text[0] != '#' || !uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)) return false;
        color = new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }
}

public sealed record ColorChange(IReadOnlyList<Rgb> Shades, int Hue = 0, int Saturation = 0, int Brightness = 0)
{
    public const int MaxShades = 8;
    public const int MaxHue = 180;
    public const int MaxStep = 100;
    private const double ShadowValue = 0.3;
    private const double LightMix = 0.55;

    public static ColorChange None { get; } = new([]);

    public bool IsNone => Shades.Count == 0 && Hue == 0 && Saturation == 0 && Brightness == 0;

    public bool IsValid => Shades.Count <= MaxShades && Shades.Count != 1 && Math.Abs(Hue) <= MaxHue && Math.Abs(Saturation) <= MaxStep && Math.Abs(Brightness) <= MaxStep;

    public bool Equals(ColorChange? other) => other is not null && Hue == other.Hue && Saturation == other.Saturation && Brightness == other.Brightness && Shades.SequenceEqual(other.Shades);

    public override int GetHashCode()
    {
        var hash = HashCode.Combine(Hue, Saturation, Brightness);
        foreach (var shade in Shades) hash = HashCode.Combine(hash, shade);
        return hash;
    }

    public static ColorChange From(Rgb main)
    {
        var (hue, saturation, value) = ToHsv(main);
        return new ColorChange([
            ToRgb(hue, Math.Min(1, saturation * 1.15), value * ShadowValue),
            ToRgb(hue, Math.Min(1, saturation * 1.08), value * 0.68),
            main,
            new Rgb(Mix(main.Red), Mix(main.Green), Mix(main.Blue)),
        ]);
    }

    public byte[] ApplyToPalette(byte[] palette, int first, int last)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var result = (byte[])palette.Clone();
        var used = Enumerable.Range(first, last - first + 1).Where(index => !IsUnused(palette, index)).ToList();
        if (used.Count == 0) return result;
        var colors = used.Select(index => new Rgb(palette[index * 3], palette[index * 3 + 1], palette[index * 3 + 2])).ToList();
        var range = RangeOf(colors);
        for (var i = 0; i < used.Count; i++)
        {
            var color = Apply(colors[i], range);
            if (color is { Red: 0, Green: 255, Blue: 0 }) color = new Rgb(0, 254, 0);
            (result[used[i] * 3], result[used[i] * 3 + 1], result[used[i] * 3 + 2]) = (color.Red, color.Green, color.Blue);
        }

        return result;
    }

    public IReadOnlyList<ClientPicture> ApplyTo(IReadOnlyList<ClientPicture> pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        if (IsNone) return pictures;
        var range = RangeOf(pictures.SelectMany(Opaque));
        var known = new Dictionary<Rgb, Rgb>();
        return pictures.Select(picture =>
        {
            var pixels = (byte[])picture.Rgba.Clone();
            for (var at = 0; at < pixels.Length; at += 4)
            {
                if (pixels[at + 3] == 0) continue;
                var color = new Rgb(pixels[at], pixels[at + 1], pixels[at + 2]);
                if (!known.TryGetValue(color, out var changed)) known[color] = changed = Apply(color, range);
                (pixels[at], pixels[at + 1], pixels[at + 2]) = (changed.Red, changed.Green, changed.Blue);
            }

            return new ClientPicture(picture.Width, picture.Height, pixels);
        }).ToList();
    }

    public static bool IsUnused(ReadOnlySpan<byte> palette, int index) => palette[index * 3] == 0 && palette[index * 3 + 1] == 255 && palette[index * 3 + 2] == 0;

    private Rgb Apply(Rgb color, (double Dark, double Light) range)
    {
        if (Shades.Count > 1)
        {
            var place = range.Light - range.Dark < 1 ? 0.5 : (color.Luminance - range.Dark) / (range.Light - range.Dark);
            color = Shade(Math.Clamp(place, 0, 1));
        }

        if (Hue == 0 && Saturation == 0 && Brightness == 0) return color;
        var (hue, saturation, value) = ToHsv(color);
        hue = (hue + Hue + 360) % 360;
        saturation = Saturation >= 0 ? saturation + (1 - saturation) * saturation * Saturation / MaxStep : saturation * (MaxStep + Saturation) / MaxStep;
        value = Brightness >= 0 ? value + (1 - value) * Brightness / MaxStep : value * (MaxStep + Brightness) / MaxStep;
        return ToRgb(hue, Math.Clamp(saturation, 0, 1), Math.Clamp(value, 0, 1));
    }

    private Rgb Shade(double place)
    {
        var at = place * (Shades.Count - 1);
        var low = Math.Min((int)at, Shades.Count - 2);
        var part = at - low;
        var (from, to) = (Shades[low], Shades[low + 1]);
        return new Rgb(Between(from.Red, to.Red), Between(from.Green, to.Green), Between(from.Blue, to.Blue));

        byte Between(byte a, byte b) => (byte)Math.Round(a + (b - a) * part, MidpointRounding.AwayFromZero);
    }

    private static (double Dark, double Light) RangeOf(IEnumerable<Rgb> colors)
    {
        double dark = 255, light = 0;
        foreach (var color in colors)
        {
            dark = Math.Min(dark, color.Luminance);
            light = Math.Max(light, color.Luminance);
        }

        return (dark, light);
    }

    private static IEnumerable<Rgb> Opaque(ClientPicture picture)
    {
        for (var at = 0; at < picture.Rgba.Length; at += 4)
        {
            if (picture.Rgba[at + 3] != 0) yield return new Rgb(picture.Rgba[at], picture.Rgba[at + 1], picture.Rgba[at + 2]);
        }
    }

    private static byte Mix(byte channel) => (byte)Math.Round(channel + (255 - channel) * LightMix, MidpointRounding.AwayFromZero);

    public static (double Hue, double Saturation, double Value) ToHsv(Rgb color)
    {
        double red = color.Red / 255.0, green = color.Green / 255.0, blue = color.Blue / 255.0;
        var high = Math.Max(red, Math.Max(green, blue));
        var spread = high - Math.Min(red, Math.Min(green, blue));
        if (spread == 0) return (0, 0, high);
        var hue = high == red ? (green - blue) / spread : high == green ? (blue - red) / spread + 2 : (red - green) / spread + 4;
        return ((hue * 60 + 360) % 360, spread / high, high);
    }

    public static Rgb ToRgb(double hue, double saturation, double value)
    {
        var sector = hue / 60 % 6;
        var chroma = value * saturation;
        var second = chroma * (1 - Math.Abs(sector % 2 - 1));
        var (red, green, blue) = (int)sector switch
        {
            0 => (chroma, second, 0.0),
            1 => (second, chroma, 0.0),
            2 => (0.0, chroma, second),
            3 => (0.0, second, chroma),
            4 => (second, 0.0, chroma),
            _ => (chroma, 0.0, second),
        };
        var rest = value - chroma;
        return new Rgb(Channel(red + rest), Channel(green + rest), Channel(blue + rest));

        static byte Channel(double part) => (byte)Math.Clamp(Math.Round(part * 255, MidpointRounding.AwayFromZero), 0, 255);
    }
}
