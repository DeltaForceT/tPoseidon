using System.Security.Cryptography;
using tPoseidon.Core.MapArt;

namespace tPoseidon.Core.Content;

public sealed record RecipeRefusal(string Pack, string Recipe, string Key, IReadOnlyList<string> Args)
{
    public string Message(IContentMessageSource? source = null) => ContentMessages.Text(Key, Args, source);
}

public sealed record MapPatchResult(IReadOnlyDictionary<string, byte[]> Files, IReadOnlySet<string> Created, IReadOnlyList<RecipeRefusal> Refusals, int Applied);

public static class MapRecipeApplier
{
    public static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public static MapPatchResult Apply(IReadOnlyList<MapRecipe> recipes, Func<string, byte[]?> pristine)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        ArgumentNullException.ThrowIfNull(pristine);
        var work = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var origin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var refusals = new List<RecipeRefusal>();
        var applied = 0;

        void Refuse(MapRecipe recipe, string key, params string[] args) => refusals.Add(new RecipeRefusal(recipe.Pack, recipe.Subject, key, args));

        byte[]? Current(string name) => work.TryGetValue(name, out var bytes) ? bytes : pristine(name);

        foreach (var recipe in recipes.OfType<NewMapRecipe>())
        {
            var copies = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var failed = false;
            if (created.Contains(recipe.NewName + ".md3"))
            {
                Refuse(recipe, ContentMessages.RecipeTargetTaken, recipe.NewName);
                continue;
            }

            foreach (var extension in recipe.Extensions)
            {
                var target = recipe.NewName + extension;
                if (pristine(target) is not null)
                {
                    Refuse(recipe, ContentMessages.RecipeTargetTaken, target);
                    failed = true;
                    break;
                }

                var source = recipe.BaseName + extension;
                var bytes = pristine(source);
                if (bytes is null)
                {
                    Refuse(recipe, ContentMessages.RecipeBaseMissing, source);
                    failed = true;
                    break;
                }

                if (!recipe.Hashes.TryGetValue(extension, out var expected))
                {
                    Refuse(recipe, ContentMessages.RecipeNoBaseHash, source);
                    failed = true;
                    break;
                }

                if (!string.Equals(HashOf(bytes), expected, StringComparison.OrdinalIgnoreCase))
                {
                    Refuse(recipe, ContentMessages.RecipeBaseMismatch, source);
                    failed = true;
                    break;
                }

                copies[target] = (byte[])bytes.Clone();
                origin[target] = source;
            }

            if (failed) continue;
            foreach (var (name, bytes) in copies)
            {
                work[name] = bytes;
                created.Add(name);
            }

            applied++;
        }

        var dressed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var recipe in recipes.OfType<MapLookRecipe>())
        {
            if (dressed.Contains(recipe.BaseName))
            {
                Refuse(recipe, ContentMessages.RecipeLookTaken, recipe.BaseName);
                continue;
            }

            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            (string Key, string[] Args)? problem = null;
            foreach (var extension in MapRecipeParser.AllExtensions)
            {
                if (!recipe.LookHashes.TryGetValue(extension, out var lookHash))
                {
                    if (MapRecipeParser.RequiredExtensions.Contains(extension, StringComparer.Ordinal)) problem ??= (ContentMessages.RecipeNoBaseHash, [recipe.LookName + extension]);
                    continue;
                }

                var name = recipe.BaseName + extension;
                var look = pristine(recipe.LookName + extension);
                var plain = pristine(origin.TryGetValue(name, out var source) ? source : name);
                if (look is null) problem ??= (ContentMessages.RecipeBaseMissing, [recipe.LookName + extension]);
                else if (!string.Equals(HashOf(look), lookHash, StringComparison.OrdinalIgnoreCase)) problem ??= (ContentMessages.RecipeBaseMismatch, [recipe.LookName + extension]);
                else if (plain is null) problem ??= (ContentMessages.RecipeBaseMissing, [name]);
                else if (!recipe.BaseHashes.TryGetValue(extension, out var plainHash)) problem ??= (ContentMessages.RecipeNoBaseHash, [name]);
                else if (!string.Equals(HashOf(plain), plainHash, StringComparison.OrdinalIgnoreCase)) problem ??= (ContentMessages.RecipeBaseMismatch, [name]);
                if (problem is not null) break;
                try
                {
                    files[name] = extension == ".md3" ? MapLooks.Dress(Current(name)!, look!, name) : look!;
                }
                catch (MapPatchException ex)
                {
                    problem = (ex.Key, [.. ex.Args]);
                    break;
                }
            }

            if (problem is { } reason)
            {
                Refuse(recipe, reason.Key, reason.Args);
                continue;
            }

            foreach (var (name, bytes) in files) work[name] = bytes;
            dressed.Add(recipe.BaseName);
            applied++;
        }

        foreach (var recipe in recipes.Where(recipe => recipe is not (NewMapRecipe or MapLookRecipe)))
        {
            var (name, expected) = recipe switch
            {
                AttributeDiffRecipe attributes => (attributes.Base, attributes.BaseSha256),
                LayerDiffRecipe layer => (layer.Base, layer.BaseSha256),
                BankTransplantDiffRecipe bank => (bank.Base, bank.BaseSha256),
                PointDiffRecipe points => (points.Base, points.BaseSha256),
                TileDiffRecipe tiles => (tiles.Base, tiles.BaseSha256),
                _ => throw new InvalidOperationException(),
            };
            var originName = origin.TryGetValue(name, out var mapped) ? mapped : name;
            var originBytes = pristine(originName);
            var current = Current(name);
            if (current is null || originBytes is null)
            {
                Refuse(recipe, ContentMessages.RecipeBaseMissing, name);
                continue;
            }

            if (expected is null)
            {
                Refuse(recipe, ContentMessages.RecipeNoBaseHash, originName);
                continue;
            }

            if (!string.Equals(HashOf(originBytes), expected, StringComparison.OrdinalIgnoreCase))
            {
                Refuse(recipe, ContentMessages.RecipeBaseMismatch, originName);
                continue;
            }

            var lenient = dressed.Contains(Path.GetFileNameWithoutExtension(name));
            try
            {
                if (recipe is BankTransplantDiffRecipe transplant)
                {
                    var donor = pristine(transplant.Donor);
                    if (donor is null)
                    {
                        Refuse(recipe, ContentMessages.RecipeBaseMissing, transplant.Donor);
                        continue;
                    }

                    if (transplant.DonorSha256 is null || !string.Equals(HashOf(donor), transplant.DonorSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        Refuse(recipe, transplant.DonorSha256 is null ? ContentMessages.RecipeNoBaseHash : ContentMessages.RecipeBaseMismatch, transplant.Donor);
                        continue;
                    }

                    work[name] = BankTransplant.AddAnimation(current, donor, transplant.Animation);
                    applied++;
                    continue;
                }

                work[name] = recipe switch
                {
                    AttributeDiffRecipe attributes => Md3Attributes.Apply(current, attributes, lenient),
                    LayerDiffRecipe layer => LyrObjects.Apply(current, layer, lenient),
                    PointDiffRecipe points => Md3PointPatch.Apply(current, points),
                    TileDiffRecipe tiles => LyrTiles.Apply(current, tiles, lenient),
                    _ => throw new InvalidOperationException(),
                };
                applied++;
            }
            catch (InvalidDataException)
            {
                Refuse(recipe, ContentMessages.RecipeBankFailed, name);
            }
            catch (MapPatchException ex)
            {
                Refuse(recipe, ex.Key, [.. ex.Args]);
            }
        }

        var changed = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, bytes) in work)
        {
            if (created.Contains(name) || pristine(name) is not { } before || !before.AsSpan().SequenceEqual(bytes)) changed[name] = bytes;
        }

        return new MapPatchResult(changed, created, refusals, applied);
    }
}
