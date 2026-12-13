using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;
using tPoseidon.Hosting;

namespace tPoseidon.Launcher;

public sealed record QualityChoice(int Value, LauncherStr Key)
{
    public string Label => Loc.T(Key);
}

public sealed record SoundChannelChoice(LauncherStr Key, int Samples2D, int Samples3D, int SamplesStream)
{
    public string Label => Loc.T(Key);
}

public sealed record ClientSetup(
    int Width,
    int Height,
    bool FullScreen,
    bool UseSound,
    int SoundFrequency,
    int SoundBits,
    int ChannelChoice,
    bool Use3DEffect,
    bool UseMapEffect,
    string ScreenShotFormat,
    int JpgQuality)
{
    public static IReadOnlyList<ClientResolution> Resolutions => ClientDisplay.Resolutions;

    public static readonly IReadOnlyList<int> SampleRates = [22050, 44100];

    public static readonly IReadOnlyList<int> BitDepths = [8, 16];

    public static readonly IReadOnlyList<SoundChannelChoice> Channels =
    [
        new(LauncherStr.LauncherClientSetupChannel, 4, 4, 1),
        new(LauncherStr.LauncherClientSetupChannel2, 8, 8, 2),
        new(LauncherStr.LauncherClientSetupChannel3, 16, 16, 2),
        new(LauncherStr.LauncherClientSetupChannel4, 32, 16, 2),
    ];

    public static readonly IReadOnlyList<string> ScreenShotFormats = ["BMP", "JPG"];

    public static readonly IReadOnlyList<QualityChoice> Qualities =
    [
        new(50, LauncherStr.LauncherClientSetupLow),
        new(75, LauncherStr.LauncherClientSetupMiddle),
        new(85, LauncherStr.LauncherClientSetupHigh),
        new(100, LauncherStr.LauncherClientSetupVeryHigh),
    ];

    public static ClientSetup Defaults { get; } = new(1024, 768, false, true, 44100, 16, 1, true, true, "JPG", 85);

    public bool IsValid =>
        Resolutions.Any(choice => choice.Width == Width && choice.Height == Height)
        && SampleRates.Contains(SoundFrequency)
        && BitDepths.Contains(SoundBits)
        && ChannelChoice >= 0 && ChannelChoice < Channels.Count
        && ScreenShotFormats.Contains(ScreenShotFormat, StringComparer.Ordinal)
        && Qualities.Any(choice => choice.Value == JpgQuality);

    public SoundChannelChoice Sound => Channels[ChannelChoice];
}

public interface IClientSetupStore
{
    ClientSetup Load(ClientSetupProfile profile);

    void Save(ClientSetupProfile profile, ClientSetup setup);

    ClientDisplay ReadDisplay(ClientSetupProfile profile);

    void SaveDisplay(ClientSetupProfile profile, ClientDisplay display);
}

[SupportedOSPlatform("windows")]
public sealed class RegistryClientSetupStore : IClientSetupStore
{
    public const string Width = RegistryClientDisplay.WidthValue;
    public const string Height = RegistryClientDisplay.HeightValue;
    public const string FullScreen = RegistryClientDisplay.FullScreenValue;
    public const string UseSound = "UseSound";
    public const string SoundStereo = "SoundStereo";
    public const string SoundFrequency = "SoundFrequency";
    public const string SoundBit = "SoundBit";
    public const string Samples2D = "2DSample";
    public const string Samples3D = "3DSample";
    public const string SamplesStream = "StreamSample";
    public const string Use3DEffect = "Use3DEffect";
    public const string UseMapEffect = "UseMapEffect";
    public const string CaptureFormat = "CaptureScreenFormat";
    public const string CaptureQuality = "CaptureScreenJPGQuality";

    public ClientSetup Load(ClientSetupProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var defaults = ClientSetup.Defaults;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(profile.KeyPath);
            if (key is null)
            {
                return defaults;
            }

            var width = Int(key, Width, defaults.Width);
            var resolution = ClientSetup.Resolutions.FirstOrDefault(choice => choice.Width == width) ?? ClientSetup.Resolutions[^1];
            var triple = (Int(key, Samples2D, -1), Int(key, Samples3D, -1), Int(key, SamplesStream, -1));
            var channel = ClientSetup.Channels.ToList().FindIndex(choice => (choice.Samples2D, choice.Samples3D, choice.SamplesStream) == triple);
            var format = key.GetValue(CaptureFormat) as string;
            return new ClientSetup(
                resolution.Width,
                resolution.Height,
                Int(key, FullScreen, 0) == 1,
                Int(key, UseSound, 1) == 1,
                Pick(ClientSetup.SampleRates, Int(key, SoundFrequency, defaults.SoundFrequency), defaults.SoundFrequency),
                Pick(ClientSetup.BitDepths, Int(key, SoundBit, defaults.SoundBits), defaults.SoundBits),
                channel < 0 ? defaults.ChannelChoice : channel,
                Int(key, Use3DEffect, 1) != 0,
                Int(key, UseMapEffect, 1) != 0,
                ClientSetup.ScreenShotFormats.Contains(format, StringComparer.Ordinal) ? format! : defaults.ScreenShotFormat,
                ClientSetup.Qualities.Any(choice => choice.Value == Int(key, CaptureQuality, -1)) ? Int(key, CaptureQuality, -1) : defaults.JpgQuality);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            throw new HostingException(Loc.F(LauncherStr.LauncherClientSetupTheClientSettingsCouldNot, ex.Message), ex);
        }
    }

    public void Save(ClientSetupProfile profile, ClientSetup setup)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(setup);
        if (!setup.IsValid)
        {
            throw new HostingException(Loc.T(LauncherStr.LauncherClientSetupTheseClientSettingsAreNot));
        }

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(profile.KeyPath, writable: true);
            key.SetValue(FullScreen, setup.FullScreen ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue(UseMapEffect, setup.UseMapEffect ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue(Use3DEffect, setup.Use3DEffect ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue(SoundFrequency, setup.SoundFrequency, RegistryValueKind.DWord);
            key.SetValue(SoundBit, setup.SoundBits, RegistryValueKind.DWord);
            key.SetValue(Samples2D, setup.Sound.Samples2D, RegistryValueKind.DWord);
            key.SetValue(Samples3D, setup.Sound.Samples3D, RegistryValueKind.DWord);
            key.SetValue(SamplesStream, setup.Sound.SamplesStream, RegistryValueKind.DWord);
            key.SetValue(UseSound, setup.UseSound ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue(SoundStereo, setup.UseSound ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue(CaptureFormat, setup.ScreenShotFormat, RegistryValueKind.String);
            key.SetValue(CaptureQuality, setup.JpgQuality, RegistryValueKind.DWord);
            key.SetValue(Width, setup.Width, RegistryValueKind.DWord);
            key.SetValue(Height, setup.Height, RegistryValueKind.DWord);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            throw new HostingException(Loc.F(LauncherStr.LauncherClientSetupTheClientSettingsCouldNot2, ex.Message), ex);
        }
    }

    public ClientDisplay ReadDisplay(ClientSetupProfile profile) => RegistryClientDisplay.Read(profile);

    public void SaveDisplay(ClientSetupProfile profile, ClientDisplay display) => RegistryClientDisplay.Write(profile, display);

    private static int Int(RegistryKey key, string name, int fallback) =>
        key.GetValue(name) is int value ? value : fallback;

    private static int Pick(IReadOnlyList<int> choices, int value, int fallback) =>
        choices.Contains(value) ? value : fallback;
}
