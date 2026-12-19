using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace tPoseidon.Panel;

public interface IMusicPlayer
{
    bool CanPlay(string file);

    bool Play(string path);

    void Halt();
}

public sealed class UnsupportedMusicPlayer : IMusicPlayer
{
    public bool CanPlay(string file) => false;

    public bool Play(string path) => false;

    public void Halt()
    {
    }
}

public static class MusicPlayers
{
    public static IMusicPlayer ForThisSystem() => OperatingSystem.IsWindows() ? new MciMusicPlayer() : new UnsupportedMusicPlayer();
}

[SupportedOSPlatform("windows")]
public sealed class MciMusicPlayer : IMusicPlayer
{
    public const int PreviewMilliseconds = 20000;

    private const string Alias = "tposeidon_music_preview";

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = "mpegvideo",
        [".wav"] = "waveaudio",
    };

    private bool _open;

    public bool CanPlay(string file) => !string.IsNullOrEmpty(file) && Types.ContainsKey(Path.GetExtension(file));

    public bool Play(string path)
    {
        Halt();
        if (!File.Exists(path) || !Types.TryGetValue(Path.GetExtension(path), out var type))
        {
            return false;
        }

        if (Send($"open \"{path}\" type {type} alias {Alias}") != 0)
        {
            return false;
        }

        _open = true;
        if (Send($"set {Alias} time format milliseconds") != 0 || Send($"play {Alias} from 0 to {PreviewMilliseconds}") != 0)
        {
            Halt();
            return false;
        }

        return true;
    }

    public void Halt()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        Send($"stop {Alias}");
        Send($"close {Alias}");
    }

    private static int Send(string command) => mciSendString(command, IntPtr.Zero, 0, IntPtr.Zero);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int mciSendString(string command, IntPtr returned, int returnLength, IntPtr callback);
}
