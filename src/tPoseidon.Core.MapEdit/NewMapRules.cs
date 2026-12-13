using System.Globalization;
using tPoseidon.Core.Content;

namespace tPoseidon.Core.MapEdit;

public static class NewMapRules
{
    public const int FirstId = NewMapFiles.FirstMapId;
    public const int LastId = NewMapFiles.LastMapId;
    public const int FileNameLimit = NewMapFiles.FileNameLimit;
    public const string Extension = ".md3";

    public static IReadOnlyList<EditRefusal> Check(IMapDataSource source, MapListEntry baseMap, int id, string name, string stem)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(baseMap);
        var problems = new List<EditRefusal>();
        if (baseMap.IsNew) problems.Add(new EditRefusal(MapStr.NewMapBaseIsNew));
        if (id < FirstId || id > LastId) problems.Add(new EditRefusal(MapStr.NewMapIdRange, FirstId, LastId));
        else if (source.UsedMapIds.Contains(id)) problems.Add(new EditRefusal(MapStr.NewMapIdTaken, id));
        if (string.IsNullOrWhiteSpace(name)) problems.Add(new EditRefusal(MapStr.NewMapNameEmpty));
        var file = baseMap.FilePrefix + stem + Extension;
        if (!MapRecipeParser.IsStem(stem)) problems.Add(new EditRefusal(MapStr.NewMapStemInvalid));
        else if (file.Length > FileNameLimit) problems.Add(new EditRefusal(MapStr.NewMapFileTooLong, file.Length, FileNameLimit));
        else if (source.MapFileTaken(stem + Extension)) problems.Add(new EditRefusal(MapStr.NewMapFileTaken, stem + Extension));
        return problems;
    }

    public static int? NextFreeId(IMapDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var used = source.UsedMapIds.ToHashSet();
        var top = used.Where(id => id is >= FirstId and <= LastId).DefaultIfEmpty(FirstId - 1).Max();
        if (top < LastId) return top + 1;
        for (var id = FirstId; id <= LastId; id++)
        {
            if (!used.Contains(id)) return id;
        }

        return null;
    }

    public static string SuggestStem(IMapDataSource source, MapListEntry baseMap)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(baseMap);
        var room = Math.Max(1, FileNameLimit - baseMap.FilePrefix.Length - Extension.Length - 4);
        var core = baseMap.ArtFile.Length > room ? baseMap.ArtFile[..room] : baseMap.ArtFile;
        for (var number = 1; number < 1000; number++)
        {
            var stem = core + "_x" + number.ToString(CultureInfo.InvariantCulture);
            if (!source.MapFileTaken(stem + Extension)) return stem;
        }

        return core + "_x";
    }
}
