namespace tPoseidon.Core.ClientArt.Import;

public sealed record PictureProfile(
    PictureKind Kind,
    int Bits,
    int? OtherBits,
    PictureLayout Layout,
    IReadOnlyList<PictureSize> Sizes,
    int OffsetX,
    int OffsetY,
    int DelayMs,
    int Samples)
{
    public bool IsMeasured => Samples > 0 && Sizes.Count > 0;

    public PictureSize Standard => Sizes[0];
}
