namespace tPoseidon.Core.Common;

public sealed record ClientLanguage(
    string Id,
    string ServiceWord,
    int CodePage,
    string TextFile,
    string? Font,
    string EnglishName,
    string NativeName)
{
    public static ClientLanguage Korean { get; } = new("ko", "korean", 949, "libconfig.dat", null, "Korean", "한국어");
    public static ClientLanguage English { get; } = new("en", "gsp", 1252, "libconfig_eng.dat", "tahoma12.fnt", "English", "English");
    public static ClientLanguage Portuguese { get; } = new("pt-BR", "gsp", 1252, "libconfig_eng.dat", "tahoma12.fnt", "Portuguese (Brazil)", "Português (Brasil)");
    public static ClientLanguage Japanese { get; } = new("ja", "japanese", 932, "libconfig_Jpn.dat", "MSPGothic.fnt", "Japanese", "日本語");
    public static ClientLanguage ChineseSimplified { get; } = new("zh-Hans", "chinese", 936, "libconfig_Chn.dat", "nsimsun.fnt", "Chinese (Simplified)", "简体中文");

    public static IReadOnlyList<ClientLanguage> All { get; } = [Korean, English, Portuguese, Japanese, ChineseSimplified];

    public string IndexFile => Path.ChangeExtension(TextFile, ".idx");

    public bool IsKorean => ReferenceEquals(this, Korean) || string.Equals(Id, Korean.Id, StringComparison.OrdinalIgnoreCase);

    public static ClientLanguage? Find(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : All.FirstOrDefault(language => string.Equals(language.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    public static ClientLanguage FromService(string? serviceWord) =>
        All.FirstOrDefault(language => string.Equals(language.ServiceWord, serviceWord?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Korean;
}
