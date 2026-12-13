namespace tPoseidon.Core.ClientArt.Studio;

public readonly record struct Shade(double Light, double Green, double Yellow)
{
    public double Strength => Math.Sqrt(Green * Green + Yellow * Yellow);

    public static Shade operator +(Shade a, Shade b) => new(a.Light + b.Light, a.Green + b.Green, a.Yellow + b.Yellow);

    public static Shade operator -(Shade a, Shade b) => new(a.Light - b.Light, a.Green - b.Green, a.Yellow - b.Yellow);

    public static Shade operator *(Shade a, double by) => new(a.Light * by, a.Green * by, a.Yellow * by);

    public static Shade Add(Shade a, Shade b) => a + b;

    public static Shade Subtract(Shade a, Shade b) => a - b;

    public static Shade Multiply(Shade a, double by) => a * by;

    public static Shade Of(Rgb color)
    {
        double red = Linear(color.Red), green = Linear(color.Green), blue = Linear(color.Blue);
        var a = Math.Cbrt(0.4122214708 * red + 0.5363325363 * green + 0.0514459929 * blue);
        var b = Math.Cbrt(0.2119034982 * red + 0.6806995451 * green + 0.1073969566 * blue);
        var c = Math.Cbrt(0.0883024619 * red + 0.2817188376 * green + 0.6299787005 * blue);
        return new Shade(0.2104542553 * a + 0.7936177850 * b - 0.0040720468 * c, 1.9779984951 * a - 2.4285922050 * b + 0.4505937099 * c, 0.0259040371 * a + 0.7827717662 * b - 0.8086757660 * c);
    }

    public Rgb ToRgb()
    {
        var a = Cube(Light + 0.3963377774 * Green + 0.2158037573 * Yellow);
        var b = Cube(Light - 0.1055613458 * Green - 0.0638541728 * Yellow);
        var c = Cube(Light - 0.0894841775 * Green - 1.2914855480 * Yellow);
        return new Rgb(Channel(4.0767416621 * a - 3.3077115913 * b + 0.2309699292 * c), Channel(-1.2684380046 * a + 2.6097574011 * b - 0.3413193965 * c), Channel(-0.0041960863 * a - 0.7034186147 * b + 1.7076147010 * c));
    }

    private static double Cube(double value) => value * value * value;

    private static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static byte Channel(double value)
    {
        value = Math.Clamp(value, 0, 1);
        value = value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
        return (byte)Math.Round(value * 255, MidpointRounding.AwayFromZero);
    }
}
