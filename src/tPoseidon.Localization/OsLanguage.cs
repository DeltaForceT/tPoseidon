using System.Runtime.InteropServices;

namespace tPoseidon.Localization;

public static partial class OsLanguage
{
    public static string? Current()
    {
        if (OperatingSystem.IsWindows())
        {
            return FromWindows(GetUserDefaultUILanguage());
        }

        foreach (var name in new[] { "LC_ALL", "LC_MESSAGES", "LANGUAGE", "LANG" })
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrWhiteSpace(value) && value != "C" && value != "POSIX")
            {
                var first = value.Split(':')[0];
                var cut = first.IndexOfAny(['.', '@']);
                return cut >= 0 ? first[..cut] : first;
            }
        }

        return null;
    }

    public static string? FromWindows(int languageId)
    {
        var primary = languageId & 0x3FF;
        return primary switch
        {
            0x12 => "ko",
            0x11 => "ja",
            0x16 => "pt-BR",
            0x04 => languageId is 0x0404 or 0x0C04 or 0x1404 ? "zh-Hant" : "zh-Hans",
            0x09 => "en",
            _ => null,
        };
    }

    [LibraryImport("kernel32.dll")]
    private static partial ushort GetUserDefaultUILanguage();
}
