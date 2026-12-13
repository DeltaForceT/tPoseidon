using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Outfits;

namespace tPoseidon.Core.Content;

public sealed record FashionPlacesRecipe(string Pack, IReadOnlyList<uint> Keys) : MapRecipe(Pack)
{
    public const string FileName = "capes.json";
    public const int MaxKeys = 400;

    public override string Format => MapRecipeFormats.FashionPlaces;

    public override string Subject => FileName;
}

public static class FashionPlaces
{
    public static IEnumerable<(string Name, byte[] Bytes)> Build(IReadOnlyCollection<uint> keys, Func<string, byte[]?> clientFile)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(clientFile);
        for (var characterType = 1; characterType <= OutfitRules.SpeciesCount; characterType++)
        {
            if (CapePlaces.BodyWithCapes(characterType) is not { } other) continue;
            var name = Stem(characterType) + ".pvt";
            if (clientFile(name) is not { } file) continue;
            byte[] grown;
            try
            {
                if (Body(characterType, clientFile) is not { } to || Body(other, clientFile) is not { } from) continue;
                grown = CapePlaces.Append(file, keys, from, to);
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
            {
                throw new MapPatchException(ContentMessages.RecipePlacesBad, name);
            }

            if (grown.Length != file.Length) yield return (name, grown);
        }
    }

    private static string Stem(int characterType) => "data/character/" + OutfitRules.BodyStem(characterType);

    private static PlacedBody? Body(int characterType, Func<string, byte[]?> clientFile)
    {
        var stem = Stem(characterType);
        if (clientFile(stem + ".nri") is not { } sprite || clientFile(stem + ".pvt") is not { } placement) return null;
        var table = new PivotTable();
        if (clientFile(stem + ".pvo") is { } older) table.Add(older);
        table.Add(placement);
        return new PlacedBody(NriFile.Parse(sprite), table);
    }
}
