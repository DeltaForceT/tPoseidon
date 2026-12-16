using tPoseidon.Core.Common;

namespace tPoseidon.Core.Translator.Preview;

public sealed record FaceChoice(ClientFont Font, int CodePage)
{
    public int Height => Font.Height;

    public int Width(string text) => Font.LineWidth(text, CodePage);

    public TextMask Render(string line) => Font.RenderLine(line, CodePage);
}

public sealed class ClientTypeface
{
    public const string KoreanFontFile = "gulim12.fnt";

    private readonly ClientFont? _korean;
    private readonly ClientFont? _local;
    private readonly int _localCodePage;

    public ClientTypeface(ClientFont? korean, ClientFont? local, int localCodePage)
    {
        if (korean is null && local is null)
        {
            throw new ArgumentException("A typeface needs at least one client font.");
        }

        _korean = korean;
        _local = local;
        _localCodePage = localCodePage;
    }

    public static ClientTypeface? Open(string clientFolder, ClientLanguage? language)
    {
        ArgumentNullException.ThrowIfNull(clientFolder);
        var korean = ClientFont.Find(clientFolder, KoreanFontFile);
        var local = language is { IsKorean: false, Font.Length: > 0 } ? ClientFont.Find(clientFolder, language.Font) : null;
        return korean is null && local is null ? null : new ClientTypeface(korean, local, language?.CodePage ?? ClientLanguage.Korean.CodePage);
    }

    public FaceChoice For(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_local is not null && !(TextRules.HasHangul(text) && _korean is not null))
        {
            return new FaceChoice(_local, _localCodePage);
        }

        return new FaceChoice(_korean ?? _local!, ClientLanguage.Korean.CodePage);
    }
}
