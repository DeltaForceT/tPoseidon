namespace tPoseidon.Core.ClientArt.Import;

public enum PictureKind
{
    ItemIcon,
    ItemDetail,
    ItemShop,
    SkillIcon,
    MonsterLook,
}

public enum PictureLayout
{
    Trimmed,
    Canvas,
}

public sealed record PictureRef(string File, int Bundle);

public sealed record PictureSize(int Width, int Height, int Count);

public static class PictureKinds
{
    public static PictureLayout LayoutOf(PictureKind kind) => kind == PictureKind.ItemIcon ? PictureLayout.Trimmed : PictureLayout.Canvas;

    public static bool IsSprite(PictureKind kind) => kind == PictureKind.MonsterLook;

    public static string Id(PictureKind kind) => kind switch
    {
        PictureKind.ItemIcon => "item-icon",
        PictureKind.ItemDetail => "item-detail",
        PictureKind.ItemShop => "item-shop",
        PictureKind.SkillIcon => "skill-icon",
        PictureKind.MonsterLook => "monster-look",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static PictureKind? Parse(string? id) => Enum.GetValues<PictureKind>().Select(kind => (PictureKind?)kind).FirstOrDefault(kind => Id(kind!.Value) == id);
}
