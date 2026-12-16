using tPoseidon.Core.Common;

namespace tPoseidon.Core.ClientArt.Import;

public static class PictureProfiler
{
    private const int ShareFloorPercent = 5;
    private const int MaxSizes = 4;
    private const double LimitPercentile = 0.98;
    private const int ReferenceBitsLow = 16;
    private const int ReferenceBitsHigh = 24;

    private sealed record Sample(int Bits, int Width, int Height, int X, int Y, int Delay);

    public static PictureProfile Measure(PictureKind kind, string clientFolder, IEnumerable<PictureRef> references)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentNullException.ThrowIfNull(references);
        var samples = new List<Sample>();
        foreach (var group in references.Where(item => item.File.Length > 0 && item.Bundle >= 0).GroupBy(item => ClientFiles.Normalize(item.File), StringComparer.OrdinalIgnoreCase))
        {
            if (Open(clientFolder, group.Key) is not { } file)
            {
                continue;
            }

            Collect(file, group.Select(item => item.Bundle).Distinct(), samples);
        }

        var layout = PictureKinds.LayoutOf(kind);
        if (samples.Count == 0)
        {
            return new PictureProfile(kind, ReferenceBitsLow, null, layout, [], 0, 0, 0, 0);
        }

        var (bits, other) = Depth(samples);
        var delay = samples.GroupBy(sample => sample.Delay).OrderByDescending(group => group.Count()).ThenBy(group => group.Key).First().Key;
        if (layout == PictureLayout.Trimmed)
        {
            var width = Percentile(samples.Select(sample => sample.Width));
            var height = Percentile(samples.Select(sample => sample.Height));
            var centerX = Median(samples.Select(sample => sample.X + sample.Width / 2.0));
            var centerY = Median(samples.Select(sample => sample.Y + sample.Height / 2.0));
            return new PictureProfile(kind, bits, other, layout, [new PictureSize(width, height, samples.Count)], centerX, centerY, delay, samples.Count);
        }

        var sizes = samples.GroupBy(sample => (sample.Width, sample.Height)).Select(group => new PictureSize(group.Key.Width, group.Key.Height, group.Count())).OrderByDescending(size => size.Count).ThenBy(size => size.Width).ThenBy(size => size.Height).ToList();
        var offered = sizes.Where(size => size.Count * 100 >= samples.Count * ShareFloorPercent).Take(MaxSizes).ToList();
        if (offered.Count == 0)
        {
            offered.Add(sizes[0]);
        }

        var top = offered[0];
        var placed = samples.Where(sample => sample.Width == top.Width && sample.Height == top.Height).GroupBy(sample => (sample.X, sample.Y)).OrderByDescending(group => group.Count()).ThenBy(group => group.Key.X).ThenBy(group => group.Key.Y).First().Key;
        return new PictureProfile(kind, bits, other, layout, offered, placed.X, placed.Y, delay, samples.Count);
    }

    private static NriFile? Open(string clientFolder, string name)
    {
        try
        {
            var path = ClientFiles.Locate(ClientFiles.Combine(clientFolder, name));
            return path is null ? null : NriFile.Parse(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void Collect(NriFile file, IEnumerable<int> bundles, List<Sample> samples)
    {
        IReadOnlyList<NriAnimation> animations;
        try
        {
            animations = file.Animations;
        }
        catch (InvalidDataException)
        {
            return;
        }

        var sizes = new Dictionary<int, (int Width, int Height)>();
        foreach (var bundle in bundles)
        {
            if (bundle >= animations.Count || animations[bundle].Frames.Count == 0 || animations[bundle].Frames[0].Layers is not [var layer])
            {
                continue;
            }

            if (!sizes.TryGetValue(layer.Image, out var size))
            {
                try
                {
                    var picture = file.ReadImage(layer.Image);
                    size = (picture.Width, picture.Height);
                }
                catch (InvalidDataException)
                {
                    continue;
                }

                sizes[layer.Image] = size;
            }

            samples.Add(new Sample(file.Bits, size.Width, size.Height, layer.X, layer.Y, animations[bundle].Frames[0].DelayMs));
        }
    }

    private static (int Bits, int? Other) Depth(List<Sample> samples)
    {
        var counts = new[] { ReferenceBitsLow, ReferenceBitsHigh }.Select(bits => (Bits: bits, Count: samples.Count(sample => sample.Bits == bits))).OrderByDescending(item => item.Count).ThenBy(item => item.Bits).ToList();
        var main = counts[0].Count == 0 ? ReferenceBitsLow : counts[0].Bits;
        var other = counts[1].Count * 100 >= samples.Count * ShareFloorPercent ? (int?)counts[1].Bits : null;
        return (main, other);
    }

    private static int Percentile(IEnumerable<int> values)
    {
        var sorted = values.Order().ToList();
        return sorted[Math.Clamp((int)Math.Ceiling(LimitPercentile * sorted.Count) - 1, 0, sorted.Count - 1)];
    }

    private static int Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return (int)Math.Round((sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2, MidpointRounding.AwayFromZero);
    }
}
