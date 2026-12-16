using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Translator;

public sealed record TranslatorFile(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("created")] bool Created,
    [property: JsonPropertyName("backup")] string? Backup,
    [property: JsonPropertyName("output")] string Output);

public sealed record TranslatorExeFile(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("backup")] string Backup,
    [property: JsonPropertyName("backupCreated")] bool BackupCreated,
    [property: JsonPropertyName("edits")] IReadOnlyList<ExeEdit> Edits);

public sealed record TranslatorStateData(
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("language")] string Language,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("appliedUtc")] DateTime AppliedUtc,
    [property: JsonPropertyName("xml")] string Xml,
    [property: JsonPropertyName("koreanCells")] long KoreanCells,
    [property: JsonPropertyName("translatedCells")] long TranslatedCells,
    [property: JsonPropertyName("untranslatedCells")] long UntranslatedCells,
    [property: JsonPropertyName("files")] IReadOnlyList<TranslatorFile> Files,
    [property: JsonPropertyName("exe")] IReadOnlyList<TranslatorExeFile>? Exe = null);

public static class TranslatorStateFile
{
    public const string FolderName = ".tposeidon-translator";
    public const string FileName = "state.json";
    public const string ReportName = "report.txt";
    public const string ReportJsonName = "report.json";
    public const string Format = "tposeidon-translator-state";
    public const int Version = 1;
    public const string BackupSuffix = ".tposeidon-original";
    public const string StagedSuffix = ".tposeidon-new";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string Folder(string clientFolder) => Path.Combine(clientFolder, FolderName);

    public static string PathOf(string clientFolder) => Path.Combine(Folder(clientFolder), FileName);

    public static TranslatorStateData? Read(string clientFolder, out bool damaged)
    {
        damaged = false;
        var path = PathOf(clientFolder);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var state = JsonSerializer.Deserialize<TranslatorStateData>(File.ReadAllBytes(path), Options);
            if (state is null || state.Format != Format || state.Version != Version || state.Files is null)
            {
                damaged = true;
                return null;
            }

            return state;
        }
        catch (JsonException)
        {
            damaged = true;
            return null;
        }
    }

    public static void Write(string clientFolder, TranslatorStateData state)
    {
        Directory.CreateDirectory(Folder(clientFolder));
        var path = PathOf(clientFolder);
        var temporary = path + StagedSuffix;
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
