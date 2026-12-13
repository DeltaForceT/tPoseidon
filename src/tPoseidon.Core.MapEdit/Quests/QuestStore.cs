using tPoseidon.Core.Game.Scripting.Library;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Core.MapEdit.Quests;

public sealed record QuestFile(QuestDefinition Quest, string JsonPath, string ScriptPath, bool HandEdited);

public sealed class QuestStore
{
    public const string SubFolder = "quests";
    public const string JsonSuffix = ".quest.json";

    private readonly string _root;

    public QuestStore(string scriptsDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(scriptsDirectory);
        _root = scriptsDirectory;
    }

    public string Folder => System.IO.Path.Combine(_root, NpcScriptStore.SubFolder, SubFolder);

    public string JsonPathOf(string id) => System.IO.Path.Combine(Folder, id + JsonSuffix);

    public string ScriptPathOf(string id) => System.IO.Path.Combine(Folder, id + ScriptLoader.Extension);

    public static string SourceNameOf(string id) => NpcScriptStore.SubFolder + "/" + SubFolder + "/" + id + ScriptLoader.Extension;

    public IReadOnlyList<QuestFile> All()
    {
        if (!Directory.Exists(Folder)) return [];
        var found = new List<QuestFile>();
        foreach (var path in Directory.EnumerateFiles(Folder, "*" + JsonSuffix).OrderBy(path => path, StringComparer.Ordinal))
        {
            var id = System.IO.Path.GetFileName(path)[..^JsonSuffix.Length];
            if (Find(id) is { } file) found.Add(file);
        }

        return found;
    }

    public QuestFile? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!QuestDefinition.IsValidId(id)) return null;
        var jsonPath = JsonPathOf(id);
        if (!File.Exists(jsonPath)) return null;
        QuestDefinition? quest;
        try
        {
            quest = QuestJson.Read(File.ReadAllText(jsonPath));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (quest is null || !string.Equals(quest.Id, id, StringComparison.Ordinal) || quest.Steps is null || quest.Prerequisites is null || quest.Rewards?.Items is null) return null;
        if (quest.Steps.Any(step => step.Items is null || step.Kills is null)) return null;
        var scriptPath = ScriptPathOf(id);
        var generated = QuestScriptWriter.Write(quest);
        var handEdited = true;
        try
        {
            handEdited = !File.Exists(scriptPath) || !string.Equals(File.ReadAllText(scriptPath), generated, StringComparison.Ordinal);
        }
        catch (IOException)
        {
            handEdited = true;
        }
        catch (UnauthorizedAccessException)
        {
            handEdited = true;
        }

        return new QuestFile(quest, jsonPath, scriptPath, handEdited);
    }

    public string Save(QuestDefinition quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        Directory.CreateDirectory(Folder);
        Write(JsonPathOf(quest.Id), QuestJson.Write(quest));
        var path = ScriptPathOf(quest.Id);
        Write(path, QuestScriptWriter.Write(quest));
        return path;
    }

    public bool Delete(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var any = false;
        foreach (var path in new[] { JsonPathOf(id), ScriptPathOf(id) })
        {
            if (!File.Exists(path)) continue;
            File.Delete(path);
            any = true;
        }

        return any;
    }

    public IReadOnlyList<ScriptSource> Sources(string? exceptId = null)
    {
        if (!Directory.Exists(Folder)) return [];
        var sources = new List<ScriptSource>();
        foreach (var path in Directory.EnumerateFiles(Folder, "*" + ScriptLoader.Extension).OrderBy(path => path, StringComparer.Ordinal))
        {
            var id = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.Equals(id, exceptId, StringComparison.Ordinal)) continue;
            try
            {
                sources.Add(new ScriptSource(SourceNameOf(id), File.ReadAllText(path)));
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
        }

        return sources;
    }

    private static void Write(string path, string text)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }
}
