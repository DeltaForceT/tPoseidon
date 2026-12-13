using tPoseidon.Core.Common;
using tPoseidon.Core.Content;

namespace tPoseidon.Hosting.Events;

public static class EventDressing
{
    public static string BaseOf(string look)
    {
        ArgumentNullException.ThrowIfNull(look);
        var cut = look.LastIndexOf(MapLooks.Marker, StringComparison.OrdinalIgnoreCase);
        return (cut > 0 ? look[..cut] : look) + ".md3";
    }

    public static string Key(ServerEvents events, DateTime now, ContentPackFolder folder)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(folder);
        var looks = events.Looks(now).Select(look => $"{look.Key}={look.Value}");
        var on = events.Running(now).SelectMany(item => item.Packs).ToHashSet(StringComparer.Ordinal);
        var packs = events.Events.SelectMany(item => item.Packs).Distinct(StringComparer.Ordinal).Select(id => $"{id}:{on.Contains(id)}:{File.Exists(folder.EnabledPath(id))}");
        return string.Join('|', looks.Concat(packs).Append(File.Exists(folder.EnabledPath(MapLooks.PackId)).ToString()));
    }

    public static bool Apply(ServerEvents events, DateTime now, ContentPackFolder folder, string? mapFolder, string name)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(folder);
        var recipes = new Dictionary<int, string>();
        foreach (var (map, look) in events.Looks(now))
        {
            if (mapFolder is null || MapLooks.Recipe(map, mapFolder, BaseOf(look), look) is not { } recipe) throw new HostingException(Loc.F(HostStr.HostEventLookMissing, look));
            recipes[map] = recipe;
        }

        var changed = MapLooks.Save(folder, name, recipes);
        var on = events.Running(now).SelectMany(item => item.Packs).ToHashSet(StringComparer.Ordinal);
        foreach (var id in events.Events.SelectMany(item => item.Packs).Distinct(StringComparer.Ordinal)) changed |= Switch(folder, id, on.Contains(id));
        return changed;
    }

    public static bool Switch(ContentPackFolder folder, string id, bool on)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (folder.Find(id) is not { } entry || entry.Enabled == on) return false;
        var result = on ? folder.Enable(id) : folder.Disable(id);
        return result.Done ? true : throw new HostingException(result.Refusal ?? id);
    }
}
