namespace tPoseidon.Core.ClientArt.Import;

public static class PictureFile
{
    public const string AnimationName = "icon";

    public static byte[] Build(PictureFitResult fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        if (!fit.Ready)
        {
            throw new InvalidOperationException("The picture is not ready to be written.");
        }

        return NriWriter.Write([fit.Picture!], [new NriAnimation(AnimationName, [new NriFrame(fit.DelayMs, [new NriLayer(0, fit.X, fit.Y, 0)])])], fit.Bits);
    }
}
