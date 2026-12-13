using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.MapEdit;

public sealed record NewMapOrigin(int BaseId, string BaseName, string BaseMd3Name, IReadOnlyList<string> Extensions);

public sealed record MapListEntry(int Id, string Name, string Md3Name, string NpcTable, string MonsterTable, NewMapOrigin? Origin = null, string FilePrefix = "")
{
    public string Display => Name.Length > 0 ? $"{Md3Name} - {Name}" : Md3Name;

    public string MapFile => Path.GetFileNameWithoutExtension(Md3Name);

    public bool IsNew => Origin is not null;

    public string ArtFile => Origin is { } origin ? Path.GetFileNameWithoutExtension(origin.BaseMd3Name) : MapFile;

    public string ArtMd3Name => Origin?.BaseMd3Name ?? Md3Name;

    public string FileName => FilePrefix + Md3Name;
}

public sealed record NewMapRequest(MapListEntry Base, int Id, string Name, string Stem);

public sealed record GateDonor(string BankFile, string Animation);

public sealed record ShopSellerEntry(int NpcType, string Name, int PosId);

public sealed record CharacterEntry(int Id, string Name, string SpriteFile);

public sealed record NpcPlacement(int PointId, int X, int Y, int Type, string Name, string SpriteFile, string TalkTable, string MessageTable)
{
    public bool ThirdEyeOnly => ThirdEye.IsNpcType(Type);
}

public sealed record SpawnEntry(int MonsterId, string Name, string SpriteFile, double Ratio, int Average, int Maximum, string TimeTable, int Region, string Table)
{
    public bool ThirdEyeOnly => ThirdEye.IsMonsterType(MonsterId);
}

public static class ThirdEye
{
    public const int FirstNpcType = 17000;
    public const int LastNpcType = 17998;
    public const int FirstMonsterType = 16000;
    public const int LastMonsterType = 16999;

    public static bool IsNpcType(int type) => type is >= FirstNpcType and <= LastNpcType;

    public static bool IsMonsterType(int type) => type is >= FirstMonsterType and <= LastMonsterType;
}

public sealed class MapDocument
{
    public required MapListEntry Map { get; init; }
    public required ZoneGeometry Geometry { get; init; }
    public required IReadOnlyList<NpcPlacement> Npcs { get; init; }
    public required IReadOnlyList<SpawnEntry> Spawns { get; init; }
    public required string ConfigFile { get; init; }
    public IReadOnlyDictionary<int, string> MapNames { get; init; } = new Dictionary<int, string>();
}

public sealed record NpcSelection(int Type, int MapId, int X, int Y, int PointId, string TalkTable, string MessageTable, string Name, bool ThirdEyeOnly);

public enum MapObjectKind
{
    Npc,
    Point,
    Region,
    Spawn,
    Art,
}

public sealed record MapProperty(string Label, string Value);

public sealed record SceneItem(
    MapObjectKind Kind,
    string Key,
    int Id,
    int Type,
    int X,
    int Y,
    int Right,
    int Bottom,
    string Label,
    string SpriteFile,
    bool ThirdEyeOnly,
    IReadOnlyList<MapProperty> Properties,
    NpcSelection? Npc,
    string EditKey = "",
    ChangeKind Change = ChangeKind.None,
    string? Problem = null)
{
    public bool IsArea => Kind is MapObjectKind.Region or MapObjectKind.Spawn && Right > X && Bottom > Y;

    public int CentreX => IsArea ? (X + Right) / 2 : X;

    public int CentreY => IsArea ? (Y + Bottom) / 2 : Y;
}

public enum LibraryKind
{
    Npcs,
    Spawns,
    Objects,
    Points,
    Tiles,
}

public enum LibraryMarker
{
    None,
    Point,
    Region,
}

public sealed record LibraryEntry(LibraryKind Kind, int Id, string Name, string SpriteFile, string AnimationName, LibraryMarker Marker, int PointOrRegionType)
{
    public string Key => $"{Kind}:{Id}:{AnimationName}:{Marker}:{PointOrRegionType}";
}
