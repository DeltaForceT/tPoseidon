namespace tPoseidon.Core.ClientArt;

public sealed record NriLayer(int Image, int X, int Y, int Flags, int Opacity = 255)
{
    public const int HorizontalFlip = 1;
    public const int VerticalFlip = 2;

    public bool FlippedHorizontally => (Flags & HorizontalFlip) != 0;

    public bool FlippedVertically => (Flags & VerticalFlip) != 0;
}

public sealed record NriFrame(int DelayMs, IReadOnlyList<NriLayer> Layers);

public sealed record NriAnimation(string Name, IReadOnlyList<NriFrame> Frames);
