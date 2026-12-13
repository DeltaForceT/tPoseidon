using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Outfits;

namespace tPoseidon.Core.Content;

public sealed record FashionPiece(long ItemId, FashionBase Base, string Name, int Level, int Price, ColorChange Change, FashionArt? Art = null)
{
    public bool IsNew => ItemId == 0;
}

public sealed record FashionSaveResult(bool Done, string? Problem, IReadOnlyList<FashionPiece> Pieces);

public sealed class FashionStore
{
    public const string PackId = "fashion";
    public const string Table = "ItemParamEx2";
    private const string Wearers = "ChrTypeFlags";
    public const int ClaimSize = 1000;
    public const int MaxName = 31;
    public const int MaxLevel = 400;
    public const int MaxPrice = 2_000_000_000;

    private readonly ContentPackFolder _folder;
    private readonly ContentBase _data;
    private readonly Func<string, byte[]?> _clientFile;
    private readonly Func<ContentOptions>? _options;

    public FashionStore(ContentPackFolder folder, ContentBase data, FashionWardrobe wardrobe, Func<string, byte[]?> clientFile, Func<ContentOptions>? options = null)
    {
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _data = data ?? throw new ArgumentNullException(nameof(data));
        Wardrobe = wardrobe ?? throw new ArgumentNullException(nameof(wardrobe));
        _clientFile = clientFile ?? throw new ArgumentNullException(nameof(clientFile));
        _options = options;
    }

    public FashionWardrobe Wardrobe { get; }

    public IReadOnlyList<FashionPiece> Pieces()
    {
        if (_folder.OpenDraft(PackId) is not { } draft || draft.Table(Table) is not { } table) return [];
        var pieces = new List<FashionPiece>();
        foreach (var row in table.Rows)
        {
            if (!long.TryParse(row.Get("ID"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || Wardrobe.Find(draft.RowLikeOf(Table, Text(id)) ?? string.Empty) is not { } source) continue;
            if (ReadRecipe(Text(id) + ".json") is not { } recipe) continue;
            var (change, art) = recipe switch
            {
                FashionDyeRecipe dye => (dye.Change, (FashionArt?)null),
                FashionPictureRecipe picture => (picture.Change, null),
                FashionArtRecipe drawn => (ColorChange.None, new FashionArt(drawn.Pictures, drawn.Animations)),
                _ => (ColorChange.None, null),
            };
            if (row.Get(Wearers) is { } wearers) source = source with { CharacterTypes = FashionWardrobe.FlagsOf(wearers) };
            pieces.Add(new FashionPiece(id, source, row.Get("Name") ?? source.Name, Number(row.Get("MinLevel"), source.Level), Number(row.Get("Value"), source.Price), change, art));
        }

        return pieces;
    }

    public FashionSaveResult Save(IReadOnlyList<FashionPiece> pieces)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        if (pieces.Count == 0) return new FashionSaveResult(true, null, []);
        var draft = Draft(out var isNew);
        var table = draft.Table(Table) ?? draft.AddTable(Table, null);
        var files = CurrentFiles(draft);
        var saved = new List<FashionPiece>();
        foreach (var piece in pieces)
        {
            var id = piece.IsNew ? NextId(draft, table) : piece.ItemId;
            if (id is not { } chosen) return new FashionSaveResult(false, ContentMessages.Text(ContentMessages.FolderNoFreeBlock, [Text(ClaimSize), Table]), []);
            var key = Text(chosen);
            foreach (var old in FileNames(key)) files.Remove(old);
            Dictionary<string, FashionRecipe> recipes;
            try
            {
                recipes = Recipes(key, piece);
            }
            catch (MapPatchException ex)
            {
                return new FashionSaveResult(false, ContentMessages.Text(ex.Key, ex.Args), []);
            }

            foreach (var (name, recipe) in recipes) files[name] = FashionRecipes.Write(recipe);
            var row = table.Rows.Find(candidate => candidate.Get("ID") == key);
            if (row is null)
            {
                row = new DraftRow();
                table.Rows.Add(row);
            }

            Fill(row, key, piece, recipes);
            if (Wardrobe.Find(piece.Base.Key) is { } original && original.CharacterTypes != piece.Base.CharacterTypes) row.Set(Wearers, FashionWardrobe.TextOf(piece.Base.CharacterTypes));
            else row.Remove(Wearers);
            draft.SetRowLike(Table, key, piece.Base.Key);
            saved.Add(piece with { ItemId = chosen, Change = piece.Art is null ? piece.Change : ColorChange.None, Art = recipes[key + ".json"] is FashionArtRecipe art ? new FashionArt(art.Pictures, art.Animations) : null });
        }

        PlaceCapes(table, files);
        return Write(draft, isNew, files, check: true) is { } problem ? new FashionSaveResult(false, problem, []) : new FashionSaveResult(true, null, saved);
    }

    public string? Remove(IReadOnlyCollection<long> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (_folder.OpenDraft(PackId) is not { } draft || draft.Table(Table) is not { } table) return null;
        var files = CurrentFiles(draft);
        foreach (var id in itemIds)
        {
            var key = Text(id);
            if (table.Rows.Find(row => row.Get("ID") == key) is not { } gone) continue;
            table.Rows.Remove(gone);
            draft.SetRowLike(Table, key, null);
            foreach (var name in FileNames(key)) files.Remove(name);
        }

        PlaceCapes(table, files);
        if (table.Rows.Count > 0) return Write(draft, false, files, check: false);
        var result = _folder.Remove(PackId);
        if (!result.Done) return result.Refusal;
        Prune(new HashSet<string>());
        return null;
    }

    private PackDraft Draft(out bool isNew)
    {
        isNew = _folder.OpenDraft(PackId) is null;
        return _folder.OpenDraft(PackId) ?? new PackDraft(PackId, ContentMessages.Text(ContentMessages.FashionPackName)) { Version = 0 };
    }

    private long? NextId(PackDraft draft, DraftTable table)
    {
        var used = table.Rows.Select(row => row.Get("ID")).ToHashSet(StringComparer.Ordinal);
        if (Free() is { } free) return free;
        var taken = ClaimFinder.Taken(Table, _folder.List().Where(entry => entry.Id != PackId && entry.Pack is not null).Select(entry => entry.Pack!), draft);
        if (ClaimFinder.Find(_data, Table, ClaimSize, taken) is not { } range) return null;
        draft.AddClaim(Table, range);
        return Free();

        long? Free()
        {
            foreach (var claim in draft.ClaimsOf(Table).OrderBy(claim => claim.From))
            {
                for (var id = claim.From; id <= claim.To; id++)
                {
                    if (!used.Contains(Text(id))) return id;
                }
            }

            return null;
        }
    }

    private Dictionary<string, FashionRecipe> Recipes(string key, FashionPiece piece)
    {
        var source = piece.Base;
        var recipes = new Dictionary<string, FashionRecipe>(StringComparer.Ordinal);
        FashionRecipe main;
        if (piece.Art is { } art)
        {
            var pictures = piece.Change.ApplyTo(art.Pictures);
            main = new FashionArtRecipe(PackId, key + FashionFiles.PictureExtension, pictures, art.Animations);
            foreach (var (letter, icon) in Icons(source))
            {
                var size = IconSize(icon);
                var picture = FashionSheet.Icon(new FashionArt(pictures, art.Animations), size.Width, size.Height);
                recipes[key + letter + ".json"] = new FashionArtRecipe(PackId, key + letter + FashionFiles.PictureExtension, [picture], [new NriAnimation("icon", [new NriFrame(50, [new NriLayer(0, 0, 0, 0)])])]);
            }
        }
        else
        {
            if (source.IsDyed)
            {
                var range = DyeRanges.Of(source.CharacterType, OutfitRules.PartOf(source.Type))!.Value;
                main = new FashionDyeRecipe(PackId, key + FashionFiles.PaletteExtension, FashionFiles.BaseOf(source.PartFile), range.First, range.Last, piece.Change);
            }
            else
            {
                main = new FashionPictureRecipe(PackId, key + FashionFiles.PictureExtension, FashionFiles.BaseOf(source.EquipFile), null, piece.Change);
            }

            foreach (var (letter, icon) in Icons(source))
            {
                var recipe = new FashionPictureRecipe(PackId, key + letter + FashionFiles.PictureExtension, FashionFiles.BaseOf(icon.File), icon.Bundle, piece.Change);
                if (Builds(recipe)) recipes[key + letter + ".json"] = recipe;
            }
        }

        FashionRecipes.Build(main, _clientFile);
        recipes[key + ".json"] = main;
        return recipes;
    }

    private bool Builds(FashionRecipe recipe)
    {
        try
        {
            return MapRecipeParser.Parse(PackId, FashionRecipes.Write(recipe)).Recipe is not null && FashionRecipes.Build(recipe, _clientFile).Length > 0;
        }
        catch (MapPatchException)
        {
            return false;
        }
    }

    private (int Width, int Height) IconSize(FashionIcon icon)
    {
        try
        {
            if (_clientFile(FashionFiles.BaseOf(icon.File)) is { } bytes)
            {
                var picture = NriFile.Parse(bytes).ReadBundle(icon.Bundle);
                return (Math.Min(picture.Width, FashionRecipes.MaxSide), Math.Min(picture.Height, FashionRecipes.MaxSide));
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            return (32, 32);
        }

        return (32, 32);
    }

    private static IEnumerable<(string Letter, FashionIcon Icon)> Icons(FashionBase source)
    {
        if (source.Inventory.IsSet) yield return ("i", source.Inventory);
        if (source.Comment.IsSet) yield return ("c", source.Comment);
        if (source.Shop.IsSet) yield return ("s", source.Shop);
    }

    private static void Fill(DraftRow row, string key, FashionPiece piece, Dictionary<string, FashionRecipe> recipes)
    {
        row.Set("ID", key);
        row.Set("Name", piece.Name.Trim());
        row.Set("MinLevel", Text(piece.Level));
        row.Set("Value", Text(piece.Price));
        var main = FashionFiles.CellOf(PackId, recipes[key + ".json"].Output);
        if (piece.Base.IsDyed)
        {
            row.Set("PartFileName", main);
        }
        else
        {
            row.Set("EquipFileName", main);
            row.Set("PivotID", Text(piece.Base.PivotKey));
        }

        Icon("i", ["InvFileName", "FileName"], ["InvBundleNum", "BundleNum"]);
        Icon("c", ["CmtFileName"], ["CmtBundleNum"]);
        Icon("s", ["ShopFileName"], ["ShopBundleNum"]);

        void Icon(string letter, string[] files, string[] bundles)
        {
            var made = recipes.TryGetValue(key + letter + ".json", out var recipe);
            foreach (var column in files)
            {
                if (made) row.Set(column, FashionFiles.CellOf(PackId, recipe!.Output));
                else row.Remove(column);
            }

            foreach (var column in bundles)
            {
                if (made) row.Set(column, "0");
                else row.Remove(column);
            }
        }
    }

    private static void PlaceCapes(DraftTable table, SortedDictionary<string, string> files)
    {
        var keys = table.Rows.Where(row => row.Get(Wearers) is not null).Select(row => uint.TryParse(row.Get("PivotID"), NumberStyles.None, CultureInfo.InvariantCulture, out var key) ? key : 0).Where(key => key != 0).Distinct().Order().ToList();
        files.Remove(FashionPlacesRecipe.FileName);
        if (keys.Count > 0) files[FashionPlacesRecipe.FileName] = FashionRecipes.Write(new FashionPlacesRecipe(PackId, keys));
    }

    private string? Write(PackDraft draft, bool isNew, SortedDictionary<string, string> files, bool check)
    {
        draft.SetFiles([]);
        draft.Version++;
        if (check && _options is { } options)
        {
            var result = _folder.Check(draft, _data, options() with { PackFolder = null, PublishedVersions = null });
            var mine = result.Packs.FirstOrDefault(pack => pack.PackId == PackId);
            if (mine is { Accepted: false }) return string.Join(" ", mine.Issues.Where(issue => issue.Severity == IssueSeverity.Error).Take(3).Select(issue => issue.Describe()));
        }

        var home = Path.Combine(_folder.Folder, PackId);
        var entries = new List<PackFile>();
        var before = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
        try
        {
            Directory.CreateDirectory(home);
            foreach (var (name, text) in files)
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                var path = Path.Combine(home, name);
                before[path] = File.Exists(path) ? File.ReadAllBytes(path) : null;
                File.WriteAllBytes(path, bytes);
                entries.Add(new PackFile(name, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), 0, 0));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Revert(before);
            return ContentMessages.Text(ContentMessages.FolderIoFailed, [home, ex.Message]);
        }

        draft.SetFiles(entries);
        var saved = isNew ? _folder.Create(draft) : _folder.Save(draft);
        if (!saved.Done)
        {
            Revert(before);
            return saved.Refusal;
        }

        Prune(files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
        return null;
    }

    private static void Revert(Dictionary<string, byte[]?> before)
    {
        foreach (var (path, bytes) in before)
        {
            if (bytes is null) File.Delete(path);
            else File.WriteAllBytes(path, bytes);
        }
    }

    private void Prune(HashSet<string> keep)
    {
        var home = Path.Combine(_folder.Folder, PackId);
        if (!Directory.Exists(home)) return;
        foreach (var path in Directory.EnumerateFiles(home, "*.json").Where(path => !keep.Contains(Path.GetFileName(path))).ToList()) File.Delete(path);
        if (!Directory.EnumerateFileSystemEntries(home).Any()) Directory.Delete(home);
    }

    private SortedDictionary<string, string> CurrentFiles(PackDraft draft)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in draft.Files)
        {
            var path = Path.Combine(_folder.Folder, PackId, file.Path);
            if (File.Exists(path)) files[file.Path] = File.ReadAllText(path, Encoding.UTF8);
        }

        return files;
    }

    private FashionRecipe? ReadRecipe(string name)
    {
        var path = Path.Combine(_folder.Folder, PackId, name);
        return File.Exists(path) ? MapRecipeParser.Parse(PackId, File.ReadAllText(path, Encoding.UTF8)).Recipe as FashionRecipe : null;
    }

    private static string[] FileNames(string key) => [key + ".json", key + "i.json", key + "c.json", key + "s.json"];

    private static int Number(string? text, int otherwise) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : otherwise;

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
