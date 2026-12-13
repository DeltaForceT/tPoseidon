namespace tPoseidon.Core.ClientArt.Studio;

public static class Materials
{
    private const int Rounds = 25;

    public static int[] Split(IReadOnlyList<Shade> shades, int most, double merge, double lightWeight)
    {
        ArgumentNullException.ThrowIfNull(shades);
        var labels = new int[shades.Count];
        if (shades.Count == 0) return labels;
        var points = shades.Select(shade => shade with { Light = shade.Light * lightWeight }).ToArray();
        var centers = new List<Shade> { points[0] };
        var far = new double[points.Length];
        Array.Fill(far, double.MaxValue);
        while (centers.Count < most)
        {
            var best = 0;
            for (var at = 0; at < points.Length; at++)
            {
                far[at] = Math.Min(far[at], Distance(points[at], centers[^1]));
                if (far[at] > far[best]) best = at;
            }

            if (far[best] < 1e-6) break;
            centers.Add(points[best]);
        }

        var counts = new int[centers.Count];
        for (var round = 0; round < Rounds; round++)
        {
            var sums = new Shade[centers.Count];
            Array.Clear(counts);
            var moved = false;
            for (var at = 0; at < points.Length; at++)
            {
                var near = Nearest(points[at], centers);
                moved |= labels[at] != near;
                labels[at] = near;
                sums[near] += points[at];
                counts[near]++;
            }

            for (var index = 0; index < centers.Count; index++)
            {
                if (counts[index] > 0) centers[index] = sums[index] * (1.0 / counts[index]);
            }

            if (!moved && round > 0) break;
        }

        while (Closest(centers, counts) is { } pair && pair.Distance < merge * merge)
        {
            var total = counts[pair.First] + counts[pair.Second];
            centers[pair.First] = (centers[pair.First] * counts[pair.First] + centers[pair.Second] * counts[pair.Second]) * (1.0 / total);
            counts[pair.First] = total;
            counts[pair.Second] = 0;
            for (var at = 0; at < labels.Length; at++)
            {
                if (labels[at] == pair.Second) labels[at] = pair.First;
            }
        }

        var numbers = new int[centers.Count];
        var next = 0;
        for (var index = 0; index < centers.Count; index++) numbers[index] = counts[index] > 0 ? next++ : -1;
        for (var at = 0; at < labels.Length; at++) labels[at] = numbers[labels[at]];
        return labels;
    }

    private static (int First, int Second, double Distance)? Closest(List<Shade> centers, int[] counts)
    {
        (int, int, double)? best = null;
        for (var first = 0; first < centers.Count; first++)
        {
            for (var second = first + 1; second < centers.Count; second++)
            {
                if (counts[first] == 0 || counts[second] == 0) continue;
                var distance = Distance(centers[first], centers[second]);
                if (best is null || distance < best.Value.Item3) best = (first, second, distance);
            }
        }

        return best;
    }

    private static int Nearest(Shade point, List<Shade> centers)
    {
        var best = 0;
        var shortest = double.MaxValue;
        for (var index = 0; index < centers.Count; index++)
        {
            var distance = Distance(point, centers[index]);
            if (distance < shortest) (best, shortest) = (index, distance);
        }

        return best;
    }

    private static double Distance(Shade a, Shade b)
    {
        var gap = a - b;
        return gap.Light * gap.Light + gap.Green * gap.Green + gap.Yellow * gap.Yellow;
    }
}
