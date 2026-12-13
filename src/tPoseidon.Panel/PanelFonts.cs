namespace tPoseidon.Panel;

public static class PanelFonts
{
    public const string Korean = "avares://tPoseidon.Panel/Assets/Fonts#Noto Sans KR Subset";
    public const string Chinese = "avares://tPoseidon.Panel/Assets/Fonts#Noto Sans SC Subset";
    public const string Japanese = "avares://tPoseidon.Panel/Assets/Fonts#Noto Sans JP Subset";

    public static string Chain(string language) => language switch
    {
        "zh-Hans" => string.Join(", ", Chinese, Korean, Japanese),
        "ja" => string.Join(", ", Japanese, Korean, Chinese),
        _ => string.Join(", ", Korean, Chinese, Japanese),
    };

    public static void Use(string language) => Tokens.CjkFallback = Chain(language);

    public static void Follow()
    {
        Use(Loc.Language);
        Loc.Changed += () => Use(Loc.Language);
    }
}
