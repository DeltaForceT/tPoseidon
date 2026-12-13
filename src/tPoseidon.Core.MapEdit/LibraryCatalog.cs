using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapArt;

namespace tPoseidon.Core.MapEdit;

public static class LibraryCatalog
{
    public static IReadOnlyList<LibraryEntry> FromCharacters(LibraryKind kind, IEnumerable<CharacterEntry> characters) =>
        characters
            .Where(character => character.SpriteFile.Length > 0)
            .OrderBy(character => character.Id)
            .Select(character => new LibraryEntry(kind, character.Id, character.Name, character.SpriteFile, string.Empty, LibraryMarker.None, 0))
            .ToList();

    public static IReadOnlyList<LibraryEntry> Objects(MapRenderer? art)
    {
        if (art is null) return [];
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var layer in art.Source.Layers)
        {
            foreach (var obj in layer.Objects)
            {
                if (obj.Name.Length > 0 && seen.Add(obj.Name) && art.Source.Sprites.Find(obj.Name) is not null) names.Add(obj.Name);
            }
        }

        return names.Select((name, index) => new LibraryEntry(LibraryKind.Objects, index, name, string.Empty, name, LibraryMarker.None, 0)).ToList();
    }

    public static IReadOnlyList<LibraryEntry> Tiles(MapRenderer? art)
    {
        if (art is null) return [];
        var entries = new List<LibraryEntry>();
        for (var set = 0; set < art.Source.TileSets.Count; set++)
        {
            for (var index = 0; index < art.Source.TileSets[set].TileCount; index++)
            {
                entries.Add(new LibraryEntry(LibraryKind.Tiles, (int)TileGrid.Compose(set, index, false, false), set.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Empty, string.Empty, LibraryMarker.None, set));
            }
        }

        return entries;
    }

    public static IReadOnlyList<LibraryEntry> Points()
    {
        var entries = new List<LibraryEntry>();
        var pointTypes = new[]
        {
            ZoneGeometry.PointTypeEntry,
            ZoneGeometry.PointTypeRestart,
            ZoneGeometry.PointTypeSpawn,
            MapPointTypes.Npc,
            MapPointTypes.Shop,
            MapPointTypes.SkillShop,
            ZoneGeometry.PointTypeRegionSpawn,
            ZoneGeometry.PointTypeTeleportArrival,
            ZoneGeometry.PointTypeMissionMonster,
            ZoneGeometry.PointTypeEscortWaypoint,
        };
        foreach (var type in pointTypes)
        {
            entries.Add(new LibraryEntry(LibraryKind.Points, type, MapScene.PointTypeName(type), string.Empty, string.Empty, LibraryMarker.Point, type));
        }

        var regionTypes = new[]
        {
            ZoneGeometry.RegionTypePortal,
            ZoneGeometry.RegionTypeMonsterMovement,
            ZoneGeometry.RegionTypeMonsterAppearance,
            ZoneGeometry.RegionTypeGuildSpawn,
        };
        foreach (var type in regionTypes)
        {
            entries.Add(new LibraryEntry(LibraryKind.Points, 100 + type, MapScene.RegionTypeName(type), string.Empty, string.Empty, LibraryMarker.Region, type));
        }

        return entries;
    }

    public static IReadOnlyList<LibraryEntry> Filter(IReadOnlyList<LibraryEntry> entries, string? text)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var needle = (text ?? string.Empty).Trim();
        if (needle.Length == 0) return entries;
        return entries
            .Where(entry => entry.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(needle, StringComparison.Ordinal)
                || entry.AnimationName.Contains(needle, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
