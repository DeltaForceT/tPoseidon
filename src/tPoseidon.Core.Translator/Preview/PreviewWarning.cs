namespace tPoseidon.Core.Translator.Preview;

public enum PreviewWarningKind
{
    Check,
    LiteralTag,
    WordTooWide,
    TooLong,
    BufferFull,
    LineTooWide,
    BoxOverflow,
    NoFont,
    NoArt,
}

public sealed record PreviewWarning(PreviewWarningKind Kind, string Where, string Detail = "");
