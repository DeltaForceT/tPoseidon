using System.Reflection;
using System.Text;
using SkiaSharp;

namespace tPoseidon.Core.Translator;

public sealed class ImageTextFonts : IDisposable
{
    private readonly SKTypeface _primary;
    private readonly string[] _languages;
    private readonly Dictionary<int, SKTypeface?> _fallback = [];
    private bool _disposed;

    private ImageTextFonts(SKTypeface primary, string[] languages)
    {
        _primary = primary;
        _languages = languages;
    }

    public static ImageTextFonts For(string language)
    {
        ArgumentException.ThrowIfNullOrEmpty(language);
        var resource = language.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "Fonts.ImageSansSC.ttf" : "Fonts.ImageSansJP.ttf";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!;
        var typeface = SKTypeface.FromStream(stream) ?? throw new InvalidOperationException("The bundled image font cannot be read.");
        return new ImageTextFonts(typeface, [language]);
    }

    public SKTypeface Primary => _primary;

    public IReadOnlyList<(string Text, SKTypeface Face)> Split(string text)
    {
        var runs = new List<(string, SKTypeface)>();
        var current = new StringBuilder();
        SKTypeface? face = null;
        foreach (var rune in text.EnumerateRunes())
        {
            var chosen = Choose(rune.Value);
            if (face is not null && !ReferenceEquals(face, chosen))
            {
                runs.Add((current.ToString(), face));
                current.Clear();
            }

            face = chosen;
            current.Append(rune.ToString());
        }

        if (face is not null)
        {
            runs.Add((current.ToString(), face));
        }

        return runs;
    }

    public float Measure(string text, float size)
    {
        var width = 0f;
        foreach (var (part, face) in Split(text))
        {
            using var font = Make(face, size);
            width += font.MeasureText(face.GetGlyphs(part));
        }

        return width;
    }

    public float CapHeight(float size)
    {
        using var font = Make(_primary, size);
        return font.Metrics.CapHeight is > 0 ? font.Metrics.CapHeight : size * 0.72f;
    }

    public static SKFont Make(SKTypeface face, float size) => new(face, size) { Edging = SKFontEdging.Antialias, Subpixel = false, Hinting = SKFontHinting.None, LinearMetrics = false };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var face in _fallback.Values)
        {
            face?.Dispose();
        }

        _primary.Dispose();
    }

    private SKTypeface Choose(int codePoint)
    {
        if (_primary.GetGlyph(codePoint) != 0)
        {
            return _primary;
        }

        if (!_fallback.TryGetValue(codePoint, out var found))
        {
            found = SKFontManager.Default.MatchCharacter(null, SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright, _languages, codePoint);
            _fallback[codePoint] = found;
        }

        return found ?? _primary;
    }
}
