namespace tPoseidon.Hosting;

public static class ClientFonts
{
    public const string FolderName = "fonts";
    public const string FolderVariable = "MT_CLIENT_FONTS";

    public static string? Locate(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        foreach (var folder in Folders())
        {
            var candidate = Path.Combine(folder, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IEnumerable<string> Folders()
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } custom)
        {
            yield return custom;
        }

        yield return Path.Combine(AppContext.BaseDirectory, FolderName);
    }
}
