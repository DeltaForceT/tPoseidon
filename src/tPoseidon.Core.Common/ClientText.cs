using System.Text;

namespace tPoseidon.Core.Common;

public static class ClientText
{
    public const int KoreanCodePage = 949;
    public const string LanguageVariable = "MT_CLIENT_LANGUAGE";

    private static Encoding _encoding;
    private static ClientLanguage? _language;

    static ClientText()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _encoding = Encoding.GetEncoding(KoreanCodePage);
        ConfigureFromEnvironment();
    }

    public static Encoding Encoding => Volatile.Read(ref _encoding);

    public static int CodePage => Encoding.CodePage;

    public static ClientLanguage? Language => Volatile.Read(ref _language);

    public static bool IsKorean => CodePage == KoreanCodePage;

    public static Encoding ForCodePage(int codePage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(codePage);
    }

    public static void Configure(ClientLanguage? language)
    {
        var encoding = ForCodePage(language?.CodePage ?? KoreanCodePage);
        Volatile.Write(ref _language, language);
        Volatile.Write(ref _encoding, encoding);
    }

    public static ClientLanguage? ConfigureFromEnvironment()
    {
        var language = ClientLanguage.Find(Environment.GetEnvironmentVariable(LanguageVariable));
        Configure(language);
        return language;
    }

    public static string Describe() => Language is { } language
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{language.EnglishName} ({language.Id}), code page {language.CodePage}")
        : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"not set, code page {KoreanCodePage}");
}
