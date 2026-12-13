namespace tPoseidon.Core.ClientArt.Studio;

public sealed record ColorSet(IReadOnlyList<Rgb> Tones, string Source)
{
    public const int Main = 3;
}

public sealed class ColorSets
{
    public const int DefaultShown = 84;
    private const int MostMaterials = 7;
    private const double Merge = 0.085;
    private const double LightWeight = 0.16;
    private const int SmallestPicture = 150;
    private const int SmallestMaterial = 45;
    private const double SmallestRange = 0.32;
    private const double MostColorDrift = 7;
    private const double GreyBelow = 0.03;
    private const double LightStep = 0.08;
    private const double OutlineLight = 0.32;
    private const int LowBits = 3;
    private static readonly double[] Places = [0, 0.16, 0.38, 0.6, 0.8];

    private readonly Dictionary<(int, int, int), (ColorSet Set, int Tone)> _places = [];

    private ColorSets(IReadOnlyList<ColorSet> all)
    {
        All = all;
        foreach (var set in all)
        {
            for (var tone = 0; tone < set.Tones.Count; tone++) _places.TryAdd(Rough(set.Tones[tone]), (set, tone));
        }
    }

    public static ColorSets Empty { get; } = new([]);

    public IReadOnlyList<ColorSet> All { get; }

    public static ColorSets Learn(IEnumerable<(string Name, ClientPicture Picture)> originals, int most = DefaultShown)
    {
        ArgumentNullException.ThrowIfNull(originals);
        var found = new List<(Shade[] Tones, string Source)>();
        foreach (var (name, picture) in originals)
        {
            var shades = new List<Shade>();
            for (var at = 0; at < picture.Rgba.Length; at += 4)
            {
                if (picture.Rgba[at + 3] >= 128) shades.Add(Shade.Of(new Rgb(picture.Rgba[at], picture.Rgba[at + 1], picture.Rgba[at + 2])));
            }

            if (shades.Count < SmallestPicture) continue;
            var labels = Materials.Split(shades, MostMaterials, Merge, LightWeight);
            foreach (var material in shades.Select((shade, at) => (Shade: shade, Label: labels[at])).GroupBy(item => item.Label))
            {
                var sorted = material.Select(item => item.Shade).OrderBy(shade => shade.Light).ToList();
                if (sorted.Count >= SmallestMaterial && Ramp(sorted) is { } tones) found.Add((tones, name));
            }
        }

        return new ColorSets(Spread(found, most).OrderBy(set => Band(set.Tones[ColorSet.Main])).ThenBy(set => set.Tones[ColorSet.Main].Light).Select(set => new ColorSet(set.Tones.Select(tone => tone.ToRgb()).ToArray(), set.Source)).ToList());
    }

    public Rgb Shift(Rgb color, int steps, ColorSet? preferred = null)
    {
        if (steps == 0) return color;
        for (var tone = 0; tone < (preferred?.Tones.Count ?? 0); tone++)
        {
            if (Rough(preferred!.Tones[tone]) == Rough(color)) return preferred.Tones[Math.Clamp(tone + steps, 0, preferred.Tones.Count - 1)];
        }

        if (_places.TryGetValue(Rough(color), out var place)) return place.Set.Tones[Math.Clamp(place.Tone + steps, 0, place.Set.Tones.Count - 1)];
        var shade = Shade.Of(color);
        return (shade with { Light = Math.Clamp(shade.Light + steps * LightStep, 0.12, 0.98) }).ToRgb();
    }

    public Rgb Outline(Rgb color, ColorSet? preferred = null)
    {
        var darkest = Shade.Of(Shift(color, -2 * ColorSet.Main, preferred));
        return (darkest.Light <= OutlineLight ? darkest : darkest with { Light = OutlineLight }).ToRgb();
    }

    private static (int, int, int) Rough(Rgb color) => (color.Red >> LowBits, color.Green >> LowBits, color.Blue >> LowBits);

    private static int Band(Shade shade) => shade.Strength < GreyBelow ? 0 : 1 + (int)((Angle(shade) + 360) % 360 / 24);

    private static List<(Shade[] Tones, string Source)> Spread(List<(Shade[] Tones, string Source)> found, int most)
    {
        var kept = new List<(Shade[] Tones, string Source)>();
        if (found.Count == 0) return kept;
        var far = new double[found.Count];
        Array.Fill(far, double.MaxValue);
        var next = 0;
        while (kept.Count < most)
        {
            kept.Add(found[next]);
            var last = found[next].Tones;
            next = 0;
            for (var at = 0; at < found.Count; at++)
            {
                far[at] = Math.Min(far[at], Gap(found[at].Tones, last));
                if (far[at] > far[next]) next = at;
            }

            if (far[next] < 1e-4) break;
        }

        return kept;
    }

    private static double Gap(Shade[] first, Shade[] second)
    {
        var gap = first[ColorSet.Main] - second[ColorSet.Main];
        return 0.5 * gap.Light * gap.Light + 2 * (gap.Green * gap.Green + gap.Yellow * gap.Yellow);
    }

    private static Shade[]? Ramp(List<Shade> sorted)
    {
        var wide = Math.Max(3, sorted.Count / 12);
        var tones = Places.Select(place => Mean(sorted, (int)(place * (sorted.Count - 1)), wide)).Append(Mean(sorted, sorted.Count - Math.Max(2, sorted.Count / 25), sorted.Count)).ToArray();
        if (tones[^1].Light - tones[0].Light < SmallestRange || tones.Select(tone => Rough(tone.ToRgb())).Distinct().Count() < tones.Length) return null;
        double low = 0, high = 0, turn = 0;
        for (var tone = 2; tone < tones.Length; tone++)
        {
            var step = Angle(tones[tone]) - Angle(tones[tone - 1]);
            turn += step > 180 ? step - 360 : step < -180 ? step + 360 : step;
            low = Math.Min(low, turn);
            high = Math.Max(high, turn);
        }

        return (high - low) * tones.Skip(2).Take(3).Average(tone => tone.Strength) > MostColorDrift ? null : tones;
    }

    private static double Angle(Shade shade) => Math.Atan2(shade.Yellow, shade.Green) * 180 / Math.PI;

    private static Shade Mean(List<Shade> sorted, int from, int count)
    {
        var sum = default(Shade);
        var taken = sorted.Skip(from).Take(count).ToList();
        foreach (var shade in taken) sum += shade;
        return sum * (1.0 / taken.Count);
    }
}
