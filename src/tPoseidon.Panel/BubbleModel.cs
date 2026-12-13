using Avalonia;
using Avalonia.Controls;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Panel;

public enum BubbleState
{
    Stopped,
    Partial,
    Running,
    Failed,
}

public static class BubbleStatus
{
    public static BubbleState From(IEnumerable<ServiceModel> services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var servers = services.Where(service => !service.IsDatabase).ToList();
        if (servers.Any(service => service.Status == ServerStatus.Crashed))
        {
            return BubbleState.Failed;
        }

        var running = servers.Count(service => service.Status == ServerStatus.Running);
        if (servers.Count > 0 && running == servers.Count)
        {
            return BubbleState.Running;
        }

        var starting = servers.Count(service => service.Status == ServerStatus.Starting);
        return running + starting > 0 ? BubbleState.Partial : BubbleState.Stopped;
    }

    public static string Describe(BubbleState state, IEnumerable<ServiceModel> services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var servers = services.Where(service => !service.IsDatabase).ToList();
        return state switch
        {
            BubbleState.Running => Loc.F(Str.BubbleModelAllServersRunning, servers.Count),
            BubbleState.Partial => Loc.F(Str.BubbleModelOfServersRunning, servers.Count(service => service.Status == ServerStatus.Running), servers.Count),
            BubbleState.Failed => Loc.F(Str.BubbleModelFailed, servers.First(service => service.Status == ServerStatus.Crashed).Name),
            _ => Loc.T(Str.BubbleModelServersStopped),
        };
    }
}

public static class BubblePlacement
{
    public const double BodySize = 104;
    public const double Pad = 16;
    public const double CellSize = BodySize + Pad * 2;

    public static bool ShouldShow(bool enabled, bool panelMinimized, bool setupOpen) => enabled && panelMinimized && !setupOpen;

    public static PixelPoint Clamp(PixelPoint topLeft, int size, IReadOnlyList<PixelRect> areas)
    {
        ArgumentNullException.ThrowIfNull(areas);
        if (areas.Count == 0)
        {
            return topLeft;
        }

        var center = new PixelPoint(topLeft.X + size / 2, topLeft.Y + size / 2);
        var area = areas.Where(candidate => candidate.Contains(center)).Cast<PixelRect?>().FirstOrDefault() ?? Nearest(center, areas);
        return new PixelPoint(
            Math.Clamp(topLeft.X, area.X, Math.Max(area.X, area.Right - size)),
            Math.Clamp(topLeft.Y, area.Y, Math.Max(area.Y, area.Bottom - size)));
    }

    public static PixelPoint Default(PixelRect area, int size) =>
        new(area.X + (area.Width - size) / 2, area.Y + (area.Height - size) / 2);

    public static (bool OnRight, bool OnBottom) Quadrant(PixelPoint topLeft, int size, PixelRect area) =>
        (topLeft.X + size / 2 > area.X + area.Width / 2, topLeft.Y + size / 2 > area.Y + area.Height / 2);

    public static PixelPoint WindowPosition(PixelPoint bodyTopLeft, double scale, Size window, bool onRight, bool onBottom)
    {
        var cellLeft = bodyTopLeft.X - (int)Math.Round(Pad * scale);
        var cellTop = bodyTopLeft.Y - (int)Math.Round(Pad * scale);
        var x = onRight ? cellLeft - (int)Math.Round((window.Width - CellSize) * scale) : cellLeft;
        var y = onBottom ? cellTop - (int)Math.Round((window.Height - CellSize) * scale) : cellTop;
        return new PixelPoint(x, y);
    }

    private static PixelRect Nearest(PixelPoint point, IReadOnlyList<PixelRect> areas) =>
        areas.OrderBy(area =>
        {
            var dx = point.X - Math.Clamp(point.X, area.X, area.Right);
            var dy = point.Y - Math.Clamp(point.Y, area.Y, area.Bottom);
            return (long)dx * dx + (long)dy * dy;
        }).First();
}

public sealed record BubbleTool(string Id, string Glyph, string Tip, Func<bool> Enabled, Func<Control, Task> Run, bool ClosesBubble);

public sealed record BubbleGroup(string Name, IReadOnlyList<BubbleTool> Tools);

public static class BubbleCatalog
{
    public const string StartAll = "start-all";
    public const string StopAll = "stop-all";
    public const string RestartAll = "restart-all";
    public const string Logs = "logs";
    public const string Backup = "backup";
    public const string Play = "play";
    public const string Gm = "gm";
    public const string Tools = "tools";
    public const string Launcher = "launcher";
    public const string Security = "security";
    public const string Settings = "settings";
    public const string Help = "help";
    public const string OpenPanel = "open-panel";
    public const string Exit = "exit";

    public static IReadOnlyList<BubbleGroup> Build(PanelTools tools, Action openPanel, Action exit)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(openPanel);
        ArgumentNullException.ThrowIfNull(exit);
        Func<bool> setUp = () => tools.Host.IsSetUp;
        Func<bool> always = () => true;
        BubbleTool Group(string id, PanelGroup group, bool needsSetup) =>
            new(id, PanelPages.Glyph(group), PanelPages.Hint(group), needsSetup ? setUp : always, Sync(_ => tools.OpenGroup(group)), true);
        return
        [
            new BubbleGroup(Loc.T(Str.BubbleModelServers),
            [
                new BubbleTool(StartAll, Glyph.Play, Loc.T(Str.BubbleModelStartAllServersOneBy), setUp, _ => tools.StartAllAsync(), false),
                new BubbleTool(StopAll, Glyph.Stop, Loc.T(Str.BubbleModelStopAllServersPostgresKeeps), setUp, _ => tools.Host.StopAllAsync(), false),
                new BubbleTool(RestartAll, Glyph.Restart, Loc.T(Str.BubbleModelStopAndStartAllServers), setUp, _ => tools.Host.RestartAllAsync(), false),
                new BubbleTool(Logs, Glyph.Log, Loc.T(Str.BubbleModelShowTheLogs), always, Sync(_ => PanelTools.OpenLogs()), true),
                new BubbleTool(Backup, Glyph.Backup, Loc.T(Str.BubbleModelBackUpTheDatabase), setUp, _ => tools.Host.BackupAsync(), false),
            ]),
            new BubbleGroup(Loc.T(Str.BubbleModelPanel),
            [
                Group(Gm, PanelGroup.Gm, true),
                new BubbleTool(Tools, PanelPages.Glyph(PanelGroup.Tools), PanelPages.Hint(PanelGroup.Tools), setUp, Sync(source => tools.BuildToolsMenu(() => (TopLevel.GetTopLevel(source) as BubbleWindow)?.Collapse()).Open(source)), false),
                Group(Launcher, PanelGroup.Launcher, true),
                Group(Security, PanelGroup.Security, false),
                Group(Settings, PanelGroup.Settings, false),
                Group(Help, PanelGroup.Help, false),
            ]),
            new BubbleGroup(Loc.T(Str.BubbleModelPlay),
            [
                new BubbleTool(Play, Glyph.Client, Loc.T(Str.BubbleModelLaunchTheGameClient), setUp, _ => tools.Host.LaunchClientAsync(), false),
                new BubbleTool(OpenPanel, Glyph.Panel, Loc.T(Str.BubbleModelOpenThePanel), always, Sync(_ => openPanel()), true),
                new BubbleTool(Exit, Glyph.Exit, Loc.T(Str.BubbleModelExitTposeidonTheServersKeep), always, Sync(_ => exit()), true),
            ]),
        ];
    }

    private static Func<Control, Task> Sync(Action<Control> action) =>
        source =>
        {
            action(source);
            return Task.CompletedTask;
        };
}
