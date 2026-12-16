using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.Translator.Preview;

internal static class WindowDraw
{
    public const string CompactFrame = "Piece_CompactView";
    public const string CompactClose = "Button_CompactClose";
    public const string DetailBox = "Piece_DetailPicBG";
    public const string DetailCell = "Piece_DetailMultiStat";
    public const int CompactTitleHeight = 12;
    public const int CompactBodyFrame = 3;
    public const int CompactSideFrame = 4;
    public const int CompactBottomFrame = 5;
    public const int CompactCloseRight = 16;
    public const int CompactCloseTop = 2;

    public static void Compact(PreviewCanvas canvas, ClientSheet common, int bodyAlpha)
    {
        var bar = common.Range(CompactFrame, 0, 3);
        var body = common.Piece(CompactFrame, CompactBodyFrame);
        var side = common.Piece(CompactFrame, CompactSideFrame);
        var bottom = common.Piece(CompactFrame, CompactBottomFrame);
        var height = canvas.Height - CompactTitleHeight;
        if (body is not null)
        {
            canvas.Stretch(body, 0, CompactTitleHeight, canvas.Width, height, bodyAlpha);
        }

        if (side is not null)
        {
            canvas.Stretch(side, 0, CompactTitleHeight, 1, height, bodyAlpha);
            canvas.Stretch(side, canvas.Width - 1, CompactTitleHeight, 1, height, bodyAlpha);
        }

        if (bottom is not null)
        {
            canvas.Stretch(bottom, 0, canvas.Height - 1, canvas.Width, 1, bodyAlpha);
        }

        if (bar.Count == 3)
        {
            canvas.Bar(bar, 0, 0, canvas.Width);
        }

        if (common.Piece(CompactClose, 0) is { } close)
        {
            canvas.Blit(close, canvas.Width - CompactCloseRight, CompactCloseTop);
        }
    }

    public static void Nine(PreviewCanvas canvas, ClientSheet sheet, string animation, int x, int y, int width, int height, int alpha = 255, int first = 0)
    {
        var pieces = sheet.Range(animation, first, 9);
        if (pieces.Count == 9)
        {
            canvas.Nine(pieces, x, y, width, height, alpha);
        }
    }

    public static void Laid(PreviewCanvas canvas, LaidText laid, FaceChoice face, int x, int y, int boxWidth, int boxHeight, uint color, bool centerBlock, bool centerLines = false, uint? shadow = null)
    {
        var block = laid.Count * laid.LineHeight;
        var top = centerBlock ? y + Math.Max(0, (boxHeight - block) / 2) : y;
        var inset = Math.Max(0, (laid.LineHeight - face.Height) / 2);
        foreach (var line in laid.Lines)
        {
            if (line.Text.Length == 0)
            {
                continue;
            }

            var left = centerLines ? x + Math.Max(0, (boxWidth - line.Width) / 2) : x;
            canvas.Text(face.Render(line.Text), left, top + line.Y + inset, color, shadow);
        }
    }

    public static void Line(PreviewCanvas canvas, string text, ClientTypeface typeface, int x, int y, int boxWidth, int boxHeight, uint color, TextAlign align, uint? shadow = null)
    {
        if (text.Length == 0)
        {
            return;
        }

        var mask = typeface.For(text).Render(text);
        var left = align switch
        {
            TextAlign.Center => x + (boxWidth - mask.Width) / 2,
            TextAlign.Right => x + boxWidth - mask.Width,
            _ => x,
        };
        canvas.Text(mask, left, y + (boxHeight - mask.Height) / 2, color, shadow);
    }

    public static string Fill(string format, params object[] values)
    {
        var text = format;
        foreach (var value in values)
        {
            var at = text.IndexOf("%d", StringComparison.Ordinal);
            if (at < 0)
            {
                at = text.IndexOf("%s", StringComparison.Ordinal);
            }

            if (at < 0)
            {
                break;
            }

            text = text.Remove(at, 2).Insert(at, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
        }

        return text;
    }
}

internal enum TextAlign
{
    Left,
    Center,
    Right,
}
