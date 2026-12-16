using tPoseidon.Core.ClientArt;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Translator.Preview;

public sealed class ClientSheet
{
    private readonly NriFile? _file;
    private readonly Dictionary<string, IReadOnlyList<ClientPicture>> _animations = new(StringComparer.Ordinal);

    private ClientSheet(NriFile? file) => _file = file;

    public bool Exists => _file is not null;

    public static ClientSheet Open(string clientFolder, string relative)
    {
        ArgumentNullException.ThrowIfNull(clientFolder);
        ArgumentNullException.ThrowIfNull(relative);
        if (ClientFiles.Locate(ClientFiles.Combine(clientFolder, relative)) is not { } path)
        {
            return new ClientSheet(null);
        }

        try
        {
            return new ClientSheet(NriFile.Parse(File.ReadAllBytes(path)));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return new ClientSheet(null);
        }
    }

    public IReadOnlyList<ClientPicture> Pieces(string animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        if (_file is null)
        {
            return [];
        }

        if (_animations.TryGetValue(animation, out var known))
        {
            return known;
        }

        var pieces = new List<ClientPicture>();
        if (_file.Animations.FirstOrDefault(item => string.Equals(item.Name, animation, StringComparison.Ordinal)) is { } found)
        {
            foreach (var frame in found.Frames)
            {
                try
                {
                    pieces.Add(frame.Layers.Count == 0 ? new ClientPicture(1, 1, new byte[4]) : Flipped(_file.ReadImage(frame.Layers[0].Image), frame.Layers[0]));
                }
                catch (InvalidDataException)
                {
                    pieces.Add(new ClientPicture(1, 1, new byte[4]));
                }
            }
        }

        _animations[animation] = pieces;
        return pieces;
    }

    public IReadOnlyList<ClientPicture> Range(string animation, int first, int count)
    {
        var pieces = Pieces(animation);
        return pieces.Count >= first + count ? [.. pieces.Skip(first).Take(count)] : [];
    }

    public ClientPicture? Piece(string animation, int index) => Pieces(animation) is { } pieces && index >= 0 && index < pieces.Count ? pieces[index] : null;

    private static ClientPicture Flipped(ClientPicture picture, NriLayer layer)
    {
        if (!layer.FlippedHorizontally && !layer.FlippedVertically)
        {
            return picture;
        }

        var rgba = new byte[picture.Rgba.Length];
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                var from = (y * picture.Width + x) * 4;
                var to = ((layer.FlippedVertically ? picture.Height - 1 - y : y) * picture.Width + (layer.FlippedHorizontally ? picture.Width - 1 - x : x)) * 4;
                Array.Copy(picture.Rgba, from, rgba, to, 4);
            }
        }

        return new ClientPicture(picture.Width, picture.Height, rgba);
    }
}
