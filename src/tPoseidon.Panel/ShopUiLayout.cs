using System.Globalization;
using tPoseidon.Core.Common;

namespace tPoseidon.Panel;

public sealed class ShopUiLayout
{
    public const string RelativeFile = "data/UI_nori/ShopUI.ucf";
    public const int DefaultWidth = 361;
    public const int DefaultHeight = 416;

    private ShopUiLayout(int width, int height, bool fromClient)
    {
        Width = width;
        Height = height;
        FromClient = fromClient;
    }

    public int Width { get; }

    public int Height { get; }

    public bool FromClient { get; }

    public static ShopUiLayout Default { get; } = new(DefaultWidth, DefaultHeight, false);

    public static ShopUiLayout Load(string? clientFolder)
    {
        if (string.IsNullOrWhiteSpace(clientFolder))
        {
            return Default;
        }

        try
        {
            var path = ClientFiles.Locate(ClientFiles.Combine(clientFolder, RelativeFile));
            return path is null ? Default : Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Default;
        }
    }

    public static ShopUiLayout Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n'))
        {
            var at = line.IndexOf('=');
            if (at <= 0)
            {
                continue;
            }

            var key = line[..at].Trim();
            if (int.TryParse(line[(at + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                values[key] = value;
            }
        }

        return values.TryGetValue("iViewDimX", out var width) && values.TryGetValue("iViewDimY", out var height) && width > 0 && height > 0
            ? new ShopUiLayout(width, height, true)
            : Default;
    }
}
