using tPoseidon.Core.Game.Scripting.Lang;
using tPoseidon.Core.Game.Scripting.Library;

namespace tPoseidon.Core.MapEdit.Scripts;

public sealed record NpcScriptFile(string Path, string RelativeName, string Text, NpcScriptReadResult Read);

public sealed class NpcScriptStore
{
    public const string SubFolder = "mapedit";

    private readonly string _directory;

    public NpcScriptStore(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        _directory = directory;
    }

    public string Directory => _directory;

    public static string FileName(int type, int map, int x, int y) => $"m{map}_n{type}_{x}_{y}{ScriptLoader.Extension}";

    public string PathFor(int type, int map, int x, int y) => System.IO.Path.Combine(_directory, SubFolder, FileName(type, map, x, y));

    public NpcScriptFile? Find(int type, int map, int x, int y)
    {
        if (!System.IO.Directory.Exists(_directory)) return null;
        foreach (var path in System.IO.Directory.EnumerateFiles(_directory, "*" + ScriptLoader.Extension, SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
        {
            string text;
            try
            {
                if (new FileInfo(path).Length > ScriptLoader.MaximumFileBytes) continue;
                text = File.ReadAllText(path);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            if (!Targets(text, type, map, x, y)) continue;
            return new NpcScriptFile(path, System.IO.Path.GetRelativePath(_directory, path).Replace('\\', '/'), text, NpcScriptReader.Read(text));
        }

        return null;
    }

    public IReadOnlyList<NpcScriptFile> All()
    {
        if (!System.IO.Directory.Exists(_directory)) return [];
        var files = new List<NpcScriptFile>();
        foreach (var path in System.IO.Directory.EnumerateFiles(_directory, "*" + ScriptLoader.Extension, SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
        {
            string text;
            try
            {
                if (new FileInfo(path).Length > ScriptLoader.MaximumFileBytes) continue;
                text = File.ReadAllText(path);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            files.Add(new NpcScriptFile(path, System.IO.Path.GetRelativePath(_directory, path).Replace('\\', '/'), text, NpcScriptReader.Read(text)));
        }

        return files;
    }

    public string Save(int type, int map, int x, int y, string text, string? existingPath = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var path = existingPath ?? PathFor(type, map, x, y);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
        return path;
    }

    public static bool Delete(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    private static bool Targets(string text, int type, int map, int x, int y)
    {
        ScriptFileAst ast;
        try
        {
            ast = Parser.Parse(text);
        }
        catch (ScriptSyntaxException)
        {
            return false;
        }

        return ast.Declarations.OfType<OverrideDeclaration>().Any(over => over.Sprite == type && over.Map == map && over.X == x && over.Y == y);
    }
}
