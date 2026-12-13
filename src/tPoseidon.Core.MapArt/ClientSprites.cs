using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.MapArt;

public static class ClientSprites
{
    public static SpriteFrame? LoadStanding(string clientFolder, string relativeFile)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentNullException.ThrowIfNull(relativeFile);
        var path = Resolve(clientFolder, relativeFile);
        if (path is null) return null;
        try
        {
            var bank = SpriteBank.Parse(File.ReadAllBytes(path), false);
            return bank.FindStanding() is { } animation ? bank.Compose(animation) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentOutOfRangeException or OverflowException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    public static ClientPicture? LoadMinimap(string clientFolder, string md3Name)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentNullException.ThrowIfNull(md3Name);
        var path = Resolve(clientFolder, Path.Combine("data", "minimap", "Mini_" + Path.GetFileNameWithoutExtension(md3Name) + ".nri"));
        if (path is null) return null;
        try
        {
            return NriFile.Parse(File.ReadAllBytes(path)).ReadImage(0);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentOutOfRangeException or OverflowException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    public static string? Resolve(string clientFolder, string relativeFile)
    {
        var trimmed = relativeFile.Trim().Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (trimmed.Length == 0) return null;
        var path = Path.GetFullPath(Path.Combine(clientFolder, trimmed));
        var root = Path.GetFullPath(clientFolder);
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        return File.Exists(path) ? path : null;
    }
}
