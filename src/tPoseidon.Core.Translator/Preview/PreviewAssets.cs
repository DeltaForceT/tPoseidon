using tPoseidon.Core.ClientArt;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Translator.Preview;

public sealed record ItemGradeInfo(uint TextColor, uint ShadowColor, string File, int Bundle, int Marks);

public sealed class PreviewTexts
{
    public const string GradeTable = "RefineLevelTable";

    private readonly IReadOnlyDictionary<string, string> _map;
    private readonly IReadOnlyDictionary<int, ItemGradeInfo> _grades;

    public PreviewTexts(IReadOnlyDictionary<string, string> map, IReadOnlyDictionary<int, ItemGradeInfo>? grades = null)
    {
        _map = map ?? throw new ArgumentNullException(nameof(map));
        _grades = grades ?? new Dictionary<int, ItemGradeInfo>();
    }

    public static IReadOnlyList<string> Tables { get; } = ["DetailedViewParams", "NewSkillUIParams", "PostBoxString", "SkillUIParams"];

    public ItemGradeInfo? Grade(int refineIndex) => _grades.TryGetValue(refineIndex, out var grade) ? grade : null;

    public static string KeyOf(string table, string key) => table + "/" + key;

    public string Get(string table, string key, string fallback = "") => _map.TryGetValue(KeyOf(table, key), out var value) ? value : fallback;

    public static string? ClientTextPath(string clientFolder, ClientLanguage? language)
    {
        ArgumentNullException.ThrowIfNull(clientFolder);
        var name = language is { IsKorean: false } ? language.TextFile : ClientLanguage.Korean.TextFile;
        return ClientFiles.Locate(ClientFiles.Combine(clientFolder, "data/" + name));
    }

    public static PreviewTexts LoadClient(string clientFolder, ClientLanguage? language, string fallbackPath)
    {
        ArgumentNullException.ThrowIfNull(clientFolder);
        ArgumentNullException.ThrowIfNull(fallbackPath);
        if (language is { IsKorean: false } && ClientTextPath(clientFolder, language) is { } applied)
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            var plain = LibConfigDatDecryptor.DecryptFile(applied);
            var xml = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.GetEncoding(language.CodePage).GetString(plain));
            return Load(LibConfigXmlReader.FromDecodedXml(xml, TranslationOverrides.None));
        }

        if (ClientTextPath(clientFolder, ClientLanguage.Korean) is { } original)
        {
            return Load(LibConfigXmlReader.FromDecodedXml(LibConfigXmlReader.DecodeFile(original), TranslationOverrides.None));
        }

        return Load(new LibConfigXmlReader(fallbackPath));
    }

    public static PreviewTexts Load(LibConfigXmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var rows = new List<(string Table, string Key, string Value)>();
        foreach (var table in Tables)
        {
            foreach (var row in reader.LoadRawRows(table))
            {
                if (row.TryGetValue("Name", out var key) && (row.TryGetValue("Value", out var value) || row.TryGetValue("String", out value)))
                {
                    rows.Add((table, key.Trim(), value));
                }
            }
        }

        var grades = new Dictionary<int, ItemGradeInfo>();
        foreach (var row in reader.LoadRawRows(GradeTable))
        {
            if (row.TryGetValue("RefineIndex", out var index) && int.TryParse(index.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var key))
            {
                grades[key] = new ItemGradeInfo(Color(row, "TextColor"), Color(row, "TextShadowColor"), row.GetValueOrDefault("FileName")?.Trim() ?? string.Empty, Number(row, "BundleNum"), Number(row, "MarkCount"));
            }
        }

        return From(rows, grades);
    }

    public static PreviewTexts From(IEnumerable<(string Table, string Key, string Value)> rows, IReadOnlyDictionary<int, ItemGradeInfo>? grades = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (table, key, value) in rows)
        {
            map[KeyOf(table, key)] = value;
        }

        return new PreviewTexts(map, grades);
    }

    private static int Number(IReadOnlyDictionary<string, string> row, string field) =>
        row.TryGetValue(field, out var value) && int.TryParse(value.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : 0;

    private static uint Color(IReadOnlyDictionary<string, string> row, string field) => (uint)Number(row, field) & 0xFFFFFF;
}

public sealed class PreviewAssets
{
    public const string CommonSheetFile = "data/UI_nori/NewCommonUI.nri";
    public const string PostSheetFile = "data/UI_nori/PostBoxUI.nri";

    public PreviewAssets(string clientFolder, ClientTypeface? typeface, ClientLanguage? language, PreviewTexts texts, Func<string, int, ClientPicture?> picture)
    {
        ArgumentNullException.ThrowIfNull(clientFolder);
        ClientFolder = clientFolder;
        Typeface = typeface;
        Language = language;
        Texts = texts ?? throw new ArgumentNullException(nameof(texts));
        Picture = picture ?? throw new ArgumentNullException(nameof(picture));
        Common = ClientSheet.Open(clientFolder, CommonSheetFile);
        Post = ClientSheet.Open(clientFolder, PostSheetFile);
    }

    private readonly Dictionary<string, ClientSheet> _sheets = new(StringComparer.OrdinalIgnoreCase);

    public ClientSheet Sheet(string relative)
    {
        ArgumentNullException.ThrowIfNull(relative);
        var key = relative.Replace('\\', '/');
        lock (_sheets)
        {
            if (!_sheets.TryGetValue(key, out var sheet))
            {
                sheet = ClientSheet.Open(ClientFolder, key);
                _sheets[key] = sheet;
            }

            return sheet;
        }
    }

    public string ClientFolder { get; }

    public ClientTypeface? Typeface { get; }

    public ClientLanguage? Language { get; }

    public PreviewTexts Texts { get; }

    public Func<string, int, ClientPicture?> Picture { get; }

    public ClientSheet Common { get; }

    public ClientSheet Post { get; }

    public int CodePage => Language?.CodePage ?? ClientLanguage.Korean.CodePage;
}

public sealed record PreviewPart(string Name, int X, int Y, int Width, int Height, LaidText? Text);

public sealed record WindowPreview(ClientPicture Picture, IReadOnlyList<PreviewWarning> Warnings, IReadOnlyList<PreviewPart> Parts)
{
    public int Width => Picture.Width;

    public int Height => Picture.Height;
}
