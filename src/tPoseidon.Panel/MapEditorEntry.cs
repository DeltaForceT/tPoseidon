using Avalonia.Controls;
using Avalonia.Layout;
using tPoseidon.Core.Content;
using tPoseidon.Core.DataCatalog.Store;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapEdit;
using tPoseidon.Hosting;
using tPoseidon.Localization;

namespace tPoseidon.Panel;

public static class MapEditorEntry
{
    private static MapEditorWindow? s_open;

    public static MapEditorWindow Open(PanelHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (s_open is { } existing)
        {
            existing.Activate();
            return existing;
        }

        var window = new MapEditorWindow(() => Source(host)) { SaveSettings = SaveSettings(host), DropsBackend = new DropsBackend(host), Music = new MapMusicModel(new GameDataBackend(host), MusicPlayers.ForThisSystem()) };
        window.Closed += (_, _) => s_open = null;
        s_open = window;
        window.Show();
        return window;
    }

    public static MapSaveSettings? SaveSettings(PanelHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var settings = host.Settings;
        if (settings is null || string.IsNullOrWhiteSpace(settings.ClientFolder)) return null;
        var maps = ClientFolder.MapFolder(settings.ClientFolder);
        return new MapSaveSettings(
            Path.Combine(host.Paths.ServerData, "content"),
            Environment.UserName,
            () => ContentBase.FromXml(GamePackRows.Merge(KrDataSupplement.Create().Apply(LibConfigXmlReader.DecodeFile(ServerClientData.LibConfigOrClient(host.Paths, settings))), ServerClientData.LibConfigOrClient(host.Paths, settings))),
            name => File.Exists(Path.Combine(maps, name)))
        {
            ScriptsFolder = Path.Combine(host.Paths.ServerData, "scripts", "npc"),
            ReloadScripts = () => tPoseidon.Core.Net.Dialogs.ScriptEngine.WriteReloadRequest(Path.Combine(host.Paths.ServerData, "scripts", "npc")),
            Reload = (timeout, ct) => ContentReloadFiles.WaitAsync(host.Paths.ServerData, ContentReloadFiles.Request(host.Paths.ServerData), timeout, ct),
            Publish = () => Task.Run(() =>
            {
                var outcome = UpdateChannel.Publish(host.Paths, settings, Loc.T(MapStr.PublishNote));
                return Loc.F(MapStr.PublishDone, outcome.Manifest.Files.Count, outcome.Record.ContentPacks is { Length: > 0 } packs ? " (" + packs + ")" : string.Empty);
            }),
        };
    }

    public static Task<IMapDataSource> Source(PanelHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return Task.Run<IMapDataSource>(() =>
        {
            var settings = host.Settings;
            if (settings is null || string.IsNullOrWhiteSpace(settings.ClientFolder) || !Directory.Exists(settings.ClientFolder))
            {
                throw new MapLoadException(Loc.T(MapStr.NotConfigured));
            }

            var libconfig = ServerClientData.LibConfigOrClient(host.Paths, settings);
            if (!File.Exists(libconfig))
            {
                throw new MapLoadException(Loc.T(MapStr.NotConfigured));
            }

            try
            {
                return new CatalogMapDataSource(libconfig, settings.ClientFolder, ClientFolder.MapFolder(settings.ClientFolder), Path.Combine(host.Paths.ServerData, ServerContentSettings.FolderName), tPoseidon.Hosting.Content.HostingContent.Catalog(libconfig, host.Paths, settings));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException or ArgumentException)
            {
                throw new MapLoadException(Loc.F(MapStr.DataFailed, ex.Message), ex);
            }
        });
    }
}
