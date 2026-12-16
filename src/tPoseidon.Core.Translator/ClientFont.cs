using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Translator;

public sealed partial class ClientFont
{
    public const int Slots = 65536;

    private readonly byte[] _widths;
    private readonly byte[] _bytes;
    private readonly int _slot;

    private ClientFont(string path, int height, byte[] widths, byte[] bytes, int slot)
    {
        Path = path;
        Height = height;
        _widths = widths;
        _bytes = bytes;
        _slot = slot;
    }

    public string Path { get; }

    public int Height { get; }

    [GeneratedRegex(@"<[^<>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    public static ClientFont? Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (bytes.Length < 4)
        {
            return null;
        }

        var height = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        if (height is < 1 or > 64)
        {
            return null;
        }

        var slot = 1 + height * ((height + 7) / 8);
        if (bytes.Length != 4 + (long)Slots * slot)
        {
            return null;
        }

        var widths = new byte[Slots];
        for (var i = 0; i < Slots; i++)
        {
            widths[i] = bytes[4 + i * slot];
        }

        return new ClientFont(path, height, widths, bytes, slot);
    }

    public static ClientFont? Find(string clientFolder, string? fontFile)
    {
        if (string.IsNullOrEmpty(fontFile))
        {
            return null;
        }

        var found = tPoseidon.Core.Common.ClientFiles.Locate(System.IO.Path.Combine(clientFolder, KrSourceCheck.DataFolder, fontFile));
        return found is null ? null : Open(found);
    }

    public int Width(string line, Encoding encoding)
    {
        var total = 0;
        var buffer = new byte[8];
        for (var i = 0; i < line.Length; i++)
        {
            var length = char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1;
            var count = encoding.GetBytes(line.AsSpan(i, length), buffer);
            i += length - 1;
            total += count switch
            {
                1 => _widths[buffer[0]],
                2 => _widths[buffer[0] | buffer[1] << 8],
                _ => 0,
            };
        }

        return total;
    }

    public int Measure(string text, int codePage)
    {
        ArgumentNullException.ThrowIfNull(text);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
        var widest = 0;
        foreach (var line in Lines(text))
        {
            widest = Math.Max(widest, Width(line, encoding));
        }

        return widest;
    }

    public static IEnumerable<string> Lines(string text)
    {
        var plain = TagPattern().Replace(text, string.Empty);
        return plain.Replace("\\n", "\n", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
    }

    public TextMask Render(string text, int codePage)
    {
        ArgumentNullException.ThrowIfNull(text);
        return RenderLines(Lines(text).ToArray(), codePage);
    }

    public TextMask RenderLine(string line, int codePage)
    {
        ArgumentNullException.ThrowIfNull(line);
        return RenderLines([line], codePage);
    }

    public int LineWidth(string line, int codePage)
    {
        ArgumentNullException.ThrowIfNull(line);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Width(line, Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback));
    }

    private TextMask RenderLines(string[] lines, int codePage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
        var width = Math.Max(1, lines.Max(line => Width(line, encoding)));
        var height = Height * lines.Length;
        var pixels = new byte[width * height];
        var rowBytes = (Height + 7) / 8;
        var buffer = new byte[8];
        for (var row = 0; row < lines.Length; row++)
        {
            var left = 0;
            var line = lines[row];
            for (var i = 0; i < line.Length; i++)
            {
                var length = char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1;
                var count = encoding.GetBytes(line.AsSpan(i, length), buffer);
                i += length - 1;
                var code = count switch
                {
                    1 => buffer[0],
                    2 => buffer[0] | buffer[1] << 8,
                    _ => -1,
                };
                if (code < 0)
                {
                    continue;
                }

                var advance = _widths[code];
                var origin = 4 + code * _slot + 1;
                for (var y = 0; y < Height; y++)
                {
                    for (var x = 0; x < advance && x < rowBytes * 8 && left + x < width; x++)
                    {
                        if ((_bytes[origin + y * rowBytes + x / 8] >> (7 - x % 8) & 1) != 0)
                        {
                            pixels[(row * Height + y) * width + left + x] = 1;
                        }
                    }
                }

                left += advance;
            }
        }

        return new TextMask(width, height, pixels);
    }
}

public sealed record TextMask(int Width, int Height, byte[] Pixels);
