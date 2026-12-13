using tPoseidon.Core.MapEdit.Quests;

namespace tPoseidon.Core.MapEdit.Scripts;

public sealed record ScriptApplyOutcome(int Saved, bool ReloadRequested, string? Error);

public sealed class NpcEditorHub
{
    private readonly IMapDataSource _source;
    private NpcScriptStore? _store;
    private Action? _requestReload;
    private readonly Dictionary<(int Type, int Map, int X, int Y), NpcDialogueEditor> _editors = [];

    public NpcEditorHub(IMapDataSource source, NpcScriptStore? store, Action? requestReload = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _store = store;
        _requestReload = requestReload;
        Quests = store is null ? null : new QuestStore(store.Directory);
    }

    public event Action? Changed;

    public void Configure(NpcScriptStore? store, Action? requestReload)
    {
        _store = store;
        _requestReload = requestReload;
        Quests = store is null ? null : new QuestStore(store.Directory);
    }

    public QuestStore? Quests { get; private set; }

    public IReadOnlyList<QuestFile> QuestFiles => Quests?.All() ?? [];

    public QuestCheckContext CheckContext(string? exceptId) => new(
        id => id is > 0 and <= int.MaxValue && _source.ItemName((int)id) is not null,
        id => _source.Monsters.Any(monster => monster.Id == id),
        QuestFiles.Where(file => !string.Equals(file.Quest.Id, exceptId, StringComparison.Ordinal)).Select(file => file.Quest).ToList());

    public string? MonsterName(long id) => _source.Monsters.FirstOrDefault(monster => monster.Id == id)?.Name;

    public IReadOnlyList<CatalogChoice> FindItems(string text, int maximum) => _source.SearchItems(text, maximum);

    public IReadOnlyList<CatalogChoice> FindMonsters(string text, int maximum)
    {
        var needle = (text ?? string.Empty).Trim();
        return _source.Monsters
            .Where(monster => needle.Length == 0 || monster.Name.Contains(needle, StringComparison.OrdinalIgnoreCase) || monster.Id.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(needle, StringComparison.Ordinal))
            .Take(maximum)
            .Select(monster => new CatalogChoice(monster.Id, monster.Name))
            .ToList();
    }

    public IReadOnlyList<NpcOffer> Offers()
    {
        var offers = new List<NpcOffer>();
        var covered = new HashSet<(int Type, int Map, int X, int Y)>();
        foreach (var (key, editor) in _editors)
        {
            covered.Add(key);
            if (!editor.InBlockSet) continue;
            var ids = new List<string>();
            CollectQuests(editor.Body, ids);
            if (ids.Count > 0) offers.Add(new NpcOffer(editor.Target.Name, editor.Target.Type, editor.Target.MapId, ids));
        }

        if (_store is null) return offers;
        foreach (var file in _store.All())
        {
            if (file.Read.Document is not { } document) continue;
            var target = document.Target;
            if (target.IsOverride && target.Map is int map && target.X is int x && target.Y is int y && covered.Contains((target.Type, map, x, y))) continue;
            var ids = new List<string>();
            CollectQuests(document.Body, ids);
            if (ids.Count == 0) continue;
            var name = target.IsOverride ? _source.Npcs.FirstOrDefault(npc => npc.Id == target.Type)?.Name ?? "#" + target.Type.ToString(System.Globalization.CultureInfo.InvariantCulture) : target.Name;
            offers.Add(new NpcOffer(name, target.Type, target.Map ?? 0, ids));
        }

        return offers;
    }

    public FlowGraph QuestChart() => FlowGraph.ForQuests(QuestFiles.Select(file => file.Quest).ToList(), Offers(), id => MonsterName(id), id => id is > 0 and <= int.MaxValue ? _source.ItemName((int)id) : null);

    public FlowGraph NpcChart(string npcName, IReadOnlyList<NpcBlock> body) => FlowGraph.ForNpc(npcName, body, id => Quests?.Find(id)?.Quest, id => id is > 0 and <= int.MaxValue ? _source.ItemName((int)id) : null);

    private static void CollectQuests(IReadOnlyList<NpcBlock> body, List<string> ids)
    {
        foreach (var block in body)
        {
            switch (block)
            {
                case QuestBlock quest:
                    ids.Add(quest.QuestId);
                    break;
                case MenuBlock menu:
                    foreach (var option in menu.Options) CollectQuests(option.Body, ids);
                    break;
                case IfBlock branch:
                    CollectQuests(branch.Then, ids);
                    CollectQuests(branch.Else, ids);
                    break;
            }
        }
    }

    public QuestEditor? OpenQuest(string id)
    {
        if (Quests is null || Quests.Find(id) is not { } file) return null;
        return new QuestEditor(Quests, file.Quest, false, CheckContext, QuestSaved);
    }

    public QuestEditor? NewQuest(string id)
    {
        if (Quests is null) return null;
        return new QuestEditor(Quests, QuestDefinition.Blank(id), true, CheckContext, QuestSaved);
    }

    public string SuggestQuestId(NpcSelection npc)
    {
        ArgumentNullException.ThrowIfNull(npc);
        var taken = QuestFiles.Select(file => file.Quest.Id).ToHashSet(StringComparer.Ordinal);
        for (var number = 1; ; number++)
        {
            var id = $"q{npc.MapId}_{npc.Type}_{number}";
            if (!taken.Contains(id)) return id;
        }
    }

    private void QuestSaved()
    {
        PendingReload = true;
        foreach (var editor in _editors.Values) editor.Recheck();
        Changed?.Invoke();
    }

    public bool HasStore => _store is not null;

    public bool PendingReload { get; private set; }

    public int Unapplied => Dirty.Count + (PendingReload ? 1 : 0);

    public IReadOnlyList<NpcDialogueEditor> Dirty => _editors.Values.Where(editor => editor.Dirty).ToList();

    public IReadOnlyList<NpcDialogueEditor> Blocked => _editors.Values.Where(editor => editor.Dirty && editor.Issues.Count > 0).ToList();

    public NpcDialogueEditor For(NpcSelection npc, string spriteFile)
    {
        ArgumentNullException.ThrowIfNull(npc);
        var key = (npc.Type, npc.MapId, npc.X, npc.Y);
        if (_editors.TryGetValue(key, out var existing)) return existing;
        var editor = new NpcDialogueEditor(new NpcEditTarget(npc.Type, npc.MapId, npc.X, npc.Y, npc.Name, spriteFile), _store, _source.OriginalMessages(npc.MessageTable), () => Quests?.Sources() ?? []);
        editor.Changed += () => Changed?.Invoke();
        editor.Saved += () => PendingReload = true;
        _editors[key] = editor;
        return editor;
    }

    public void Forget(NpcSelection npc)
    {
        ArgumentNullException.ThrowIfNull(npc);
        _editors.Remove((npc.Type, npc.MapId, npc.X, npc.Y));
    }

    public IReadOnlyList<ShopSellerEntry> Sellers(MapListEntry map) => _source.ShopSellers(map);

    public string? ItemName(long itemId) => itemId is > 0 and <= int.MaxValue ? _source.ItemName((int)itemId) : null;

    public ScriptApplyOutcome ApplyAll()
    {
        var saved = 0;
        foreach (var editor in Dirty)
        {
            if (editor.Issues.Count > 0) return new ScriptApplyOutcome(saved, false, editor.Target.Name + ": " + editor.Issues[0].Message);
            var outcome = editor.Save();
            if (outcome.Error is not null) return new ScriptApplyOutcome(saved, false, outcome.Error);
            if (outcome.Path is not null) saved++;
        }

        if (_store is null) return new ScriptApplyOutcome(saved, false, null);
        _requestReload?.Invoke();
        PendingReload = false;
        return new ScriptApplyOutcome(saved, _requestReload is not null, null);
    }
}
