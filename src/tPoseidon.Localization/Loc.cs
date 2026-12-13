using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace tPoseidon.Localization;

public sealed record LanguageInfo(string Code, string NativeName, string EnglishName);

public static class Loc
{
    public const string Source = "en";

    private static readonly LanguageInfo[] Known =
    [
        new("en", "English", "English"),
        new("ko", "한국어", "Korean"),
        new("zh-Hans", "简体中文", "Simplified Chinese"),
        new("ja", "日本語", "Japanese"),
        new("pt-BR", "Português (Brasil)", "Brazilian Portuguese"),
    ];

    private static readonly object Gate = new();
    private static readonly List<Assembly> Sources = [];
    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConditionalWeakTable<string, Track> Tracked = new();
    private static Assembly? _last;
    private static string _language = Source;
    private static CultureInfo _culture = BuildCulture(Source);

    public static event Action? Changed;

    public static IReadOnlyList<LanguageInfo> Languages => Known;

    public static string Language => _language;

    public static CultureInfo Culture => _culture;

    public static IReadOnlyList<Assembly> Registered
    {
        get
        {
            lock (Gate)
            {
                return [.. Sources];
            }
        }
    }

    public static void Register(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        lock (Gate)
        {
            if (Sources.Contains(assembly))
            {
                return;
            }

            Sources.Add(assembly);
            Tables.Clear();
        }
    }

    public static LanguageInfo Info(string code) => Known.FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase)) ?? Known[0];

    public static bool IsKnown(string? code) => code is not null && Known.Any(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase));

    public static string Detect(string? operatingSystemLanguage)
    {
        if (string.IsNullOrWhiteSpace(operatingSystemLanguage))
        {
            return Source;
        }

        var name = operatingSystemLanguage.Trim().Replace('_', '-');
        var lower = name.ToLowerInvariant();
        if (lower.StartsWith("zh", StringComparison.Ordinal))
        {
            return lower.Contains("hant", StringComparison.Ordinal) || lower.EndsWith("-tw", StringComparison.Ordinal) || lower.EndsWith("-hk", StringComparison.Ordinal) ? Source : "zh-Hans";
        }

        if (lower.StartsWith("pt", StringComparison.Ordinal))
        {
            return "pt-BR";
        }

        var primary = lower.Split('-')[0];
        return Known.FirstOrDefault(language => language.Code.Equals(primary, StringComparison.OrdinalIgnoreCase))?.Code ?? Source;
    }

    public static string DetectFromOperatingSystem() => Detect(OsLanguage.Current());

    public static string Resolve(string? choice) => string.IsNullOrWhiteSpace(choice) || choice.Equals("auto", StringComparison.OrdinalIgnoreCase) ? DetectFromOperatingSystem() : Detect(choice);

    public static bool SetLanguage(string code)
    {
        if (!IsKnown(code))
        {
            return false;
        }

        var resolved = Info(code).Code;
        if (string.Equals(resolved, _language, StringComparison.Ordinal))
        {
            return true;
        }

        _language = resolved;
        _culture = BuildCulture(resolved);
        Changed?.Invoke();
        return true;
    }

    public static string T<TKey>(TKey key)
        where TKey : struct, Enum
    {
        Ensure(typeof(TKey).Assembly);
        var text = Lookup(key.ToString());
        return Track.Mark(text, key.ToString(), null);
    }

    public static string F<TKey>(TKey key, params object?[] args)
        where TKey : struct, Enum
    {
        Ensure(typeof(TKey).Assembly);
        var name = key.ToString();
        var text = Format(Lookup(name), args);
        return Track.Mark(text, name, args);
    }

    public static string Plain<TKey>(TKey key)
        where TKey : struct, Enum
    {
        Ensure(typeof(TKey).Assembly);
        return Lookup(key.ToString());
    }

    private static void Ensure(Assembly assembly)
    {
        if (ReferenceEquals(assembly, _last))
        {
            return;
        }

        Register(assembly);
        _last = assembly;
    }

    public static string Lookup(string name) => Lookup(name, _language);

    public static string Lookup(string name, string language)
    {
        if (!string.Equals(language, Source, StringComparison.OrdinalIgnoreCase) && Table(language).TryGetValue(name, out var translated) && translated.Length > 0)
        {
            return translated;
        }

        return Table(Source).TryGetValue(name, out var english) ? english : name;
    }

    public static bool Has(string name, string language) => Table(language).TryGetValue(name, out var text) && text.Length > 0;

    public static IReadOnlyDictionary<string, string> TableOf(string language) => Table(language);

    public static string Format(string pattern, object?[] args) => args.Length == 0 ? pattern : string.Format(_culture, pattern, args);

    public static bool IsTracked(string? text) => text is not null && Tracked.TryGetValue(text, out _);

    public static string? Refresh(string? current)
    {
        if (current is null || !Tracked.TryGetValue(current, out var track))
        {
            return null;
        }

        var args = track.Args is null ? null : track.Args.Select(arg => arg is string text ? Refresh(text) ?? text : arg).ToArray();
        var text2 = args is null ? Lookup(track.Name) : Format(Lookup(track.Name), args);
        return Track.Mark(text2, track.Name, args);
    }

    private static Dictionary<string, string> Table(string language)
    {
        lock (Gate)
        {
            if (Tables.TryGetValue(language, out var existing))
            {
                return existing;
            }

            var merged = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var assembly in Sources)
            {
                var resource = assembly.GetManifestResourceNames().FirstOrDefault(name => name.EndsWith("Lang." + language + ".json", StringComparison.OrdinalIgnoreCase));
                if (resource is null)
                {
                    continue;
                }

                using var stream = assembly.GetManifestResourceStream(resource)!;
                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
                foreach (var (name, text) in entries)
                {
                    merged[name] = text;
                }
            }

            Tables[language] = merged;
            return merged;
        }
    }

    public static CultureInfo BuildCulture(string language)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        var number = culture.NumberFormat;
        var date = culture.DateTimeFormat;
        switch (language)
        {
            case "pt-BR":
                number.NumberDecimalSeparator = ",";
                number.NumberGroupSeparator = ".";
                number.CurrencyDecimalSeparator = ",";
                number.CurrencyGroupSeparator = ".";
                number.PercentDecimalSeparator = ",";
                number.PercentGroupSeparator = ".";
                date.ShortDatePattern = "dd/MM/yyyy";
                date.LongDatePattern = "dddd, d 'de' MMMM 'de' yyyy";
                date.ShortTimePattern = "HH:mm";
                date.LongTimePattern = "HH:mm:ss";
                date.DateSeparator = "/";
                date.AbbreviatedDayNames = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];
                date.DayNames = ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];
                date.AbbreviatedMonthNames = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez", string.Empty];
                date.MonthNames = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro", string.Empty];
                break;
            case "ko":
                date.ShortDatePattern = "yyyy. M. d.";
                date.LongDatePattern = "yyyy년 M월 d일 dddd";
                date.ShortTimePattern = "HH:mm";
                date.LongTimePattern = "HH:mm:ss";
                date.DateSeparator = ". ";
                date.DayNames = ["일요일", "월요일", "화요일", "수요일", "목요일", "금요일", "토요일"];
                date.AbbreviatedDayNames = ["일", "월", "화", "수", "목", "금", "토"];
                break;
            case "ja":
                date.ShortDatePattern = "yyyy/MM/dd";
                date.LongDatePattern = "yyyy年M月d日dddd";
                date.ShortTimePattern = "H:mm";
                date.LongTimePattern = "H:mm:ss";
                date.DayNames = ["日曜日", "月曜日", "火曜日", "水曜日", "木曜日", "金曜日", "土曜日"];
                date.AbbreviatedDayNames = ["日", "月", "火", "水", "木", "金", "土"];
                break;
            case "zh-Hans":
                date.ShortDatePattern = "yyyy/M/d";
                date.LongDatePattern = "yyyy年M月d日dddd";
                date.ShortTimePattern = "HH:mm";
                date.LongTimePattern = "HH:mm:ss";
                date.DayNames = ["星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六"];
                date.AbbreviatedDayNames = ["周日", "周一", "周二", "周三", "周四", "周五", "周六"];
                break;
            default:
                date.ShortDatePattern = "yyyy-MM-dd";
                date.ShortTimePattern = "HH:mm";
                date.LongTimePattern = "HH:mm:ss";
                break;
        }

        return culture;
    }

    private sealed class Track
    {
        public required string Name { get; init; }

        public object?[]? Args { get; init; }

        public static string Mark(string text, string name, object?[]? args)
        {
            if (text.Length == 0)
            {
                return text;
            }

            var unique = new string(text.AsSpan());
            Tracked.AddOrUpdate(unique, new Track { Name = name, Args = args is { Length: > 0 } ? args : null });
            return unique;
        }
    }
}
