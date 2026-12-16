using System.Globalization;
using System.Text.Json;

namespace tPoseidon.Core.LibConfig;

public sealed record PackReloadResult(string RequestId, string Server, bool Reloaded, int Cells, string Message, DateTimeOffset At);

public static class PackReloadFiles
{
    public const string SkillsSection = "skills";

    public const string ItemsSection = "items";

    public const string MonstersSection = "monsters";

    public const string RecipesSection = "recipes";

    public const string SetsSection = "sets";

    public const string PetsSection = "pets";

    public const string GrowthSection = "growth";

    public const string BoxesSection = "boxes";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string RequestPath(string dataDirectory, string section) => Path.Combine(dataDirectory, $"pack-reload-{section}.request");

    public static string ResultPath(string dataDirectory, string section, string server) => Path.Combine(dataDirectory, $"pack-reload-{section}-result.{server}.json");

    public static string Request(string dataDirectory, string section)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentException.ThrowIfNullOrEmpty(section);
        Directory.CreateDirectory(dataDirectory);
        var id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllText(RequestPath(dataDirectory, section), id);
        return id;
    }

    public static string? ReadToken(string dataDirectory, string section)
    {
        var path = RequestPath(dataDirectory, section);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var token = File.ReadAllText(path).Trim();
            return token.Length == 0 ? null : token;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static void Write(string dataDirectory, string section, PackReloadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Directory.CreateDirectory(dataDirectory);
        var path = ResultPath(dataDirectory, section, result.Server);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(result, Json));
        File.Move(temporary, path, true);
    }

    public static IReadOnlyList<PackReloadResult> Read(string dataDirectory, string section, string requestId)
    {
        if (!Directory.Exists(dataDirectory))
        {
            return [];
        }

        var found = new List<PackReloadResult>();
        foreach (var path in Directory.EnumerateFiles(dataDirectory, $"pack-reload-{section}-result.*.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<PackReloadResult>(File.ReadAllText(path), Json) is { } result && string.Equals(result.RequestId, requestId, StringComparison.Ordinal))
                {
                    found.Add(result);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
            }
        }

        return found;
    }

    public static async Task<IReadOnlyList<PackReloadResult>> WaitAsync(string dataDirectory, string section, string requestId, int expected, TimeSpan timeout, CancellationToken ct)
    {
        var until = DateTimeOffset.UtcNow + timeout;
        IReadOnlyList<PackReloadResult> seen = [];
        while (DateTimeOffset.UtcNow < until)
        {
            seen = Read(dataDirectory, section, requestId);
            if (seen.Count >= Math.Max(1, expected))
            {
                return seen;
            }

            await Task.Delay(200, ct).ConfigureAwait(false);
        }

        return Read(dataDirectory, section, requestId);
    }
}

public sealed class PackReloadWatcher
{
    private readonly string _dataDirectory;
    private readonly string _section;
    private string? _seen;

    public PackReloadWatcher(string dataDirectory, string section)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentException.ThrowIfNullOrEmpty(section);
        _dataDirectory = dataDirectory;
        _section = section;
        _seen = PackReloadFiles.ReadToken(dataDirectory, section);
    }

    public string? Take()
    {
        var token = PackReloadFiles.ReadToken(_dataDirectory, _section);
        if (token is null || string.Equals(token, _seen, StringComparison.Ordinal))
        {
            return null;
        }

        _seen = token;
        return token;
    }
}
