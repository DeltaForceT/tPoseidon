namespace tPoseidon.Core.Translator;

public sealed record ImageFilePlan(string Key, byte[]? Bytes, TextFileOutcome Outcome);

public static class ImageTextTranslator
{
    public static IReadOnlyList<ImageFilePlan> Plan(IReadOnlyList<ImageTextEntry> entries, Func<string, byte[]?> open, Func<string, string?> lookup, ImageTextFonts fonts, Action<ImageTextEntry, ImagePaintResult>? observe = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(fonts);
        var plans = new List<ImageFilePlan>();
        foreach (var group in entries.GroupBy(entry => entry.File, StringComparer.OrdinalIgnoreCase))
        {
            var bytes = open(group.Key);
            if (bytes is null)
            {
                continue;
            }

            var file = NriPixelFile.TryOpen(bytes);
            if (file is null || !file.Editable)
            {
                plans.Add(new ImageFilePlan(group.Key, null, new TextFileOutcome(group.Key, "unreadable", 0, 0)));
                continue;
            }

            var changed = 0;
            var left = 0;
            foreach (var image in group.GroupBy(entry => entry.Image))
            {
                if (!file.TryReadImage(image.Key, out var width, out var height, out var pixels))
                {
                    left += image.Count();
                    continue;
                }

                var touched = false;
                foreach (var entry in image)
                {
                    if (lookup(entry.Korean) is not { } text)
                    {
                        left++;
                        continue;
                    }

                    var result = ImageTextPainter.Paint(pixels, width, height, entry, text, fonts);
                    observe?.Invoke(entry, result);
                    if (result.Status == ImagePaintStatus.Painted)
                    {
                        changed++;
                        touched = true;
                    }
                    else
                    {
                        left++;
                    }
                }

                if (touched)
                {
                    file.TryWriteImage(image.Key, pixels);
                }
            }

            plans.Add(changed == 0
                ? new ImageFilePlan(group.Key, null, new TextFileOutcome(group.Key, "unchanged", 0, left))
                : new ImageFilePlan(group.Key, file.ToBytes(), new TextFileOutcome(group.Key, "translated", changed, left)));
        }

        return plans;
    }
}
