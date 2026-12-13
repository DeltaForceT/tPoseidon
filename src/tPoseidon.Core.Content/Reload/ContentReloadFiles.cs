using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Content;

public sealed record ContentReloadOutcomeFile(
    string RequestId,
    string State,
    int PacksLoaded,
    int PacksRefused,
    int MapsChanged,
    int NpcsPlaced,
    int NpcsRemoved,
    int MonstersRespawned,
    string Fingerprint,
    DateTimeOffset At,
    IReadOnlyList<string> Messages);

public static class ContentReloadFiles
{
    public const string RequestFile = "content-reload.request";
    public const string ResultFile = "content-reload-result.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };

    public static string Request(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        Directory.CreateDirectory(dataDirectory);
        var id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllText(Path.Combine(dataDirectory, RequestFile), id);
        return id;
    }

    public static string? ReadToken(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        var path = Path.Combine(dataDirectory, RequestFile);
        if (!File.Exists(path)) return null;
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

    public static void Write(string dataDirectory, string requestId, ContentReloadResult result)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(result);
        var file = new ContentReloadOutcomeFile(requestId, result.State.ToString(), result.PacksLoaded, result.PacksRefused, result.Changes.Count, result.Outcome.NpcsPlaced, result.Outcome.NpcsRemoved, result.Outcome.MonstersRespawned, result.Fingerprint, result.At, result.Messages);
        var path = Path.Combine(dataDirectory, ResultFile);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(file, Json));
        File.Move(temporary, path, true);
    }

    public static ContentReloadOutcomeFile? Read(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        var path = Path.Combine(dataDirectory, ResultFile);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<ContentReloadOutcomeFile>(File.ReadAllText(path), Json);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    public static async Task<ContentReloadOutcomeFile?> WaitAsync(string dataDirectory, string requestId, TimeSpan timeout, CancellationToken ct)
    {
        var until = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < until)
        {
            if (Read(dataDirectory) is { } result && string.Equals(result.RequestId, requestId, StringComparison.Ordinal)) return result;
            await Task.Delay(250, ct).ConfigureAwait(false);
        }

        return null;
    }
}

public sealed class ContentReloadWatcher
{
    private readonly string _dataDirectory;
    private string? _seen;

    public ContentReloadWatcher(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        _dataDirectory = dataDirectory;
        _seen = ContentReloadFiles.ReadToken(dataDirectory);
    }

    public string Request()
    {
        var token = ContentReloadFiles.Request(_dataDirectory);
        _seen = token;
        return token;
    }

    public string? Take()
    {
        var token = ContentReloadFiles.ReadToken(_dataDirectory);
        if (token is null || string.Equals(token, _seen, StringComparison.Ordinal)) return null;
        _seen = token;
        return token;
    }
}
