using System.Globalization;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Core.MapEdit.Quests;

public enum FlowNodeKind
{
    Start,
    Page,
    Menu,
    Option,
    Condition,
    Action,
    Service,
    Quest,
    Step,
    Reward,
    Finish,
    Terminal,
    Npc,
    Monster,
    Item,
    Require,
}

public sealed record FlowNode(string Id, FlowNodeKind Kind, string Title, string Detail, IReadOnlyList<int> Path, string? Problem = null, string? QuestId = null)
{
    public int Layer { get; init; }

    public int Row { get; init; }
}

public sealed record FlowEdge(string From, string To, string Label);

public sealed record NpcOffer(string NpcName, int Type, int Map, IReadOnlyList<string> Quests);

public sealed class FlowGraph
{
    public const int ColumnWidth = 230;
    public const int RowHeight = 92;
    public const int NodeWidth = 190;
    public const int NodeHeight = 64;

    private readonly List<FlowNode> _nodes = [];
    private readonly List<FlowEdge> _edges = [];

    private FlowGraph()
    {
    }

    public IReadOnlyList<FlowNode> Nodes => _nodes;

    public IReadOnlyList<FlowEdge> Edges => _edges;

    public IReadOnlyList<FlowNode> Problems => _nodes.Where(node => node.Problem is not null).ToList();

    public int Layers => _nodes.Count == 0 ? 0 : _nodes.Max(node => node.Layer) + 1;

    public int Rows => _nodes.Count == 0 ? 0 : _nodes.Max(node => node.Row) + 1;

    public int Width => Layers == 0 ? 0 : (Layers - 1) * ColumnWidth + NodeWidth;

    public int Height => Rows == 0 ? 0 : (Rows - 1) * RowHeight + NodeHeight;

    public FlowNode? Find(string id) => _nodes.FirstOrDefault(node => node.Id == id);

    public static (int X, int Y) Position(FlowNode node) => (node.Layer * ColumnWidth, node.Row * RowHeight);

    public static FlowGraph ForNpc(string npcName, IReadOnlyList<NpcBlock> body, Func<string, QuestDefinition?> quests, Func<long, string?> itemName)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(quests);
        ArgumentNullException.ThrowIfNull(itemName);
        var graph = new FlowGraph();
        var builder = new NpcBuilder(graph, quests, itemName);
        var start = graph.Add(FlowNodeKind.Start, npcName, string.Empty, []);
        var ends = builder.Chain(body, [(start, string.Empty)], []);
        if (ends.Count > 0)
        {
            var finish = graph.Add(FlowNodeKind.Terminal, Loc.T(MapStr.FlowEnd), string.Empty, []);
            foreach (var (from, label) in ends) graph.Link(from, finish, label);
        }

        graph.Layout();
        return graph;
    }

    public static FlowGraph ForQuests(IReadOnlyList<QuestDefinition> quests, IReadOnlyList<NpcOffer> offers, Func<long, string?> monsterName, Func<long, string?> itemName)
    {
        ArgumentNullException.ThrowIfNull(quests);
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(monsterName);
        ArgumentNullException.ThrowIfNull(itemName);
        var graph = new FlowGraph();
        var questNodes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var quest in quests.OrderBy(quest => quest.Id, StringComparer.Ordinal))
        {
            var offered = offers.Any(offer => offer.Quests.Contains(quest.Id, StringComparer.Ordinal));
            var problem = offered ? null : Loc.T(MapStr.FlowNobodyOffers);
            questNodes[quest.Id] = graph.Add(FlowNodeKind.Quest, quest.Title.Length > 0 ? quest.Title : quest.Id, Loc.F(MapStr.FlowQuestDetail, quest.Steps.Count, quest.MinLevel), [], problem, quest.Id);
        }

        var monsters = new Dictionary<long, string>();
        var items = new Dictionary<long, string>();
        foreach (var offer in offers)
        {
            var npc = graph.Add(FlowNodeKind.Npc, offer.NpcName, Loc.F(MapStr.FlowNpcDetail, offer.Type, offer.Map), []);
            foreach (var id in offer.Quests.Distinct(StringComparer.Ordinal))
            {
                if (questNodes.TryGetValue(id, out var questNode))
                {
                    graph.Link(npc, questNode, Loc.T(MapStr.FlowOffers));
                    continue;
                }

                var missing = graph.Add(FlowNodeKind.Quest, id, string.Empty, [], Loc.F(MapStr.FlowQuestMissing, id), id);
                graph.Link(npc, missing, Loc.T(MapStr.FlowOffers));
            }
        }

        foreach (var quest in quests)
        {
            var node = questNodes[quest.Id];
            foreach (var prerequisite in quest.Prerequisites)
            {
                if (prerequisite.Kind == PrerequisiteKind.ScriptQuestDone)
                {
                    if (questNodes.TryGetValue(prerequisite.Quest, out var prior)) graph.Link(prior, node, Loc.T(MapStr.FlowUnlocks));
                    else graph.Link(graph.Add(FlowNodeKind.Quest, prerequisite.Quest, string.Empty, [], Loc.F(MapStr.FlowQuestMissing, prerequisite.Quest), prerequisite.Quest), node, Loc.T(MapStr.FlowUnlocks));
                }
                else
                {
                    graph.Link(graph.Add(FlowNodeKind.Require, Loc.F(MapStr.FlowOriginalQuest, prerequisite.Quest), string.Empty, []), node, Loc.T(MapStr.FlowUnlocks));
                }
            }

            for (var i = 0; i < quest.Steps.Count; i++)
            {
                foreach (var kill in quest.Steps[i].Kills)
                {
                    if (!monsters.TryGetValue(kill.MonsterId, out var monster)) monsters[kill.MonsterId] = monster = graph.Add(FlowNodeKind.Monster, monsterName(kill.MonsterId) ?? kill.Label, kill.MonsterId.ToString(CultureInfo.InvariantCulture), [], monsterName(kill.MonsterId) is null ? Loc.F(MapStr.FlowUnknownId, kill.MonsterId) : null);
                    graph.Link(monster, node, Loc.F(MapStr.FlowKillLabel, i + 1, kill.Count));
                }

                foreach (var item in quest.Steps[i].Items)
                {
                    if (!items.TryGetValue(item.ItemId, out var found)) items[item.ItemId] = found = graph.Add(FlowNodeKind.Item, itemName(item.ItemId) ?? item.Label, item.ItemId.ToString(CultureInfo.InvariantCulture), [], itemName(item.ItemId) is null ? Loc.F(MapStr.FlowUnknownId, item.ItemId) : null);
                    graph.Link(found, node, Loc.F(MapStr.FlowBringLabel, i + 1, item.Count));
                }
            }

            foreach (var grant in quest.Rewards.Items)
            {
                if (!items.TryGetValue(grant.ItemId, out var found)) items[grant.ItemId] = found = graph.Add(FlowNodeKind.Item, itemName(grant.ItemId) ?? grant.Label, grant.ItemId.ToString(CultureInfo.InvariantCulture), [], itemName(grant.ItemId) is null ? Loc.F(MapStr.FlowUnknownId, grant.ItemId) : null);
                graph.Link(node, found, Loc.F(MapStr.FlowRewardLabel, grant.Count));
            }
        }

        graph.Layout();
        return graph;
    }

    private string Add(FlowNodeKind kind, string title, string detail, IReadOnlyList<int> path, string? problem = null, string? questId = null)
    {
        var id = "n" + (_nodes.Count + 1).ToString(CultureInfo.InvariantCulture);
        _nodes.Add(new FlowNode(id, kind, title, detail, path, problem, questId));
        return id;
    }

    private void Link(string from, string to, string label) => _edges.Add(new FlowEdge(from, to, label));

    private void Mark(string id, string problem)
    {
        var index = _nodes.FindIndex(node => node.Id == id);
        if (index >= 0 && _nodes[index].Problem is null) _nodes[index] = _nodes[index] with { Problem = problem };
    }

    private void Layout()
    {
        var layer = _nodes.ToDictionary(node => node.Id, _ => 0);
        var successors = _nodes.ToDictionary(node => node.Id, _ => new List<string>());
        foreach (var edge in _edges) successors[edge.From].Add(edge.To);
        var state = new Dictionary<string, int>();
        var back = new List<FlowEdge>();
        var order = new List<string>();

        void Visit(string id)
        {
            state[id] = 1;
            foreach (var next in successors[id])
            {
                if (!state.TryGetValue(next, out var seen)) Visit(next);
                else if (seen == 1) back.Add(new FlowEdge(id, next, string.Empty));
            }

            state[id] = 2;
            order.Add(id);
        }

        var hasIncoming = _edges.Select(edge => edge.To).ToHashSet();
        foreach (var node in _nodes.Where(node => !hasIncoming.Contains(node.Id))) if (!state.ContainsKey(node.Id)) Visit(node.Id);
        foreach (var node in _nodes) if (!state.ContainsKey(node.Id)) Visit(node.Id);
        foreach (var edge in back) Mark(edge.To, Loc.T(MapStr.FlowCycle));
        var skip = back.Select(edge => (edge.From, edge.To)).ToHashSet();
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var id = order[i];
            foreach (var next in successors[id])
            {
                if (skip.Contains((id, next))) continue;
                layer[next] = Math.Max(layer[next], layer[id] + 1);
            }
        }

        var rows = new Dictionary<int, int>();
        var placed = new Dictionary<string, int>();
        foreach (var node in _nodes.OrderBy(node => layer[node.Id]).ThenBy(node => int.Parse(node.Id[1..], CultureInfo.InvariantCulture)))
        {
            var parents = _edges.Where(edge => edge.To == node.Id && placed.ContainsKey(edge.From) && layer[edge.From] < layer[node.Id]).Select(edge => placed[edge.From]).ToList();
            var wanted = parents.Count == 0 ? 0 : parents.Min();
            var current = layer[node.Id];
            var row = Math.Max(wanted, rows.GetValueOrDefault(current, 0));
            placed[node.Id] = row;
            rows[current] = row + 1;
        }

        for (var i = 0; i < _nodes.Count; i++) _nodes[i] = _nodes[i] with { Layer = layer[_nodes[i].Id], Row = placed[_nodes[i].Id] };
    }

    private sealed class NpcBuilder(FlowGraph graph, Func<string, QuestDefinition?> quests, Func<long, string?> itemName)
    {
        public List<(string From, string Label)> Chain(IReadOnlyList<NpcBlock> blocks, List<(string From, string Label)> incoming, IReadOnlyList<int> listPath)
        {
            var open = incoming;
            var index = 0;
            while (index < blocks.Count)
            {
                var block = blocks[index];
                var path = listPath.Append(index).ToList();
                switch (block)
                {
                    case SayBlock or NextBlock or TellBlock:
                    {
                        var run = Take(blocks, index, static item => item is SayBlock or NextBlock or TellBlock);
                        var said = run.OfType<SayBlock>().Select(say => say.Text).Where(text => text.Length > 0).ToList();
                        var node = graph.Add(FlowNodeKind.Page, said.Count > 0 ? Excerpt(said[0]) : Loc.T(MapStr.FlowMessage), Loc.F(MapStr.FlowPages, run.Count(item => item is NextBlock) + 1), path, said.Count == 0 && run.All(item => item is NextBlock) ? Loc.T(MapStr.FlowEmptyPage) : null);
                        Connect(open, node);
                        open = [(node, string.Empty)];
                        index += run.Count;
                        continue;
                    }

                    case GiveMoneyBlock or TakeMoneyBlock or GiveMyShopCashBlock or TakeMyShopCashBlock or GiveExpBlock or GiveTmBlock or GiveItemBlock or TakeItemBlock or SetQuestStateBlock or SetVariableBlock:
                    {
                        var run = Take(blocks, index, static item => item is GiveMoneyBlock or TakeMoneyBlock or GiveExpBlock or GiveTmBlock or GiveItemBlock or TakeItemBlock or SetQuestStateBlock or SetVariableBlock);
                        var node = graph.Add(FlowNodeKind.Action, Describe(run[0]), string.Join("; ", run.Skip(1).Select(Describe)), path);
                        Connect(open, node);
                        open = [(node, string.Empty)];
                        index += run.Count;
                        continue;
                    }

                    case MenuBlock menu:
                        open = Menu(menu, path, open);
                        break;
                    case IfBlock branch:
                        open = Branch(branch, path, open);
                        break;
                    case QuestBlock quest:
                        Quest(quest, path, open);
                        open = [];
                        break;
                    case CloseBlock:
                        open = Terminal(Loc.T(MapStr.FlowClose), path, open);
                        break;
                    case EndBlock:
                        open = Terminal(Loc.T(MapStr.FlowEnd), path, open);
                        break;
                    case FallbackBlock:
                        open = Terminal(Loc.T(MapStr.FlowFallback), path, open);
                        break;
                    case WarpBlock warp:
                        open = Service(Loc.F(MapStr.FlowWarp, warp.Map, warp.X, warp.Y), path, open);
                        break;
                    case OpenShopBlock shop:
                        open = Service(Loc.F(MapStr.FlowShop, shop.NpcType), path, open);
                        break;
                    case OpenFunctionBlock function:
                        open = Service(Loc.F(MapStr.FlowFunction, function.Function), path, open);
                        break;
                }

                index++;
            }

            return open;
        }

        private static List<NpcBlock> Take(IReadOnlyList<NpcBlock> blocks, int start, Func<NpcBlock, bool> match)
        {
            var run = new List<NpcBlock>();
            for (var i = start; i < blocks.Count && match(blocks[i]); i++) run.Add(blocks[i]);
            return run;
        }

        private void Connect(List<(string From, string Label)> open, string to)
        {
            foreach (var (from, label) in open) graph.Link(from, to, label);
        }

        private List<(string From, string Label)> Terminal(string title, IReadOnlyList<int> path, List<(string From, string Label)> open)
        {
            var node = graph.Add(FlowNodeKind.Terminal, title, string.Empty, path);
            Connect(open, node);
            return [];
        }

        private List<(string From, string Label)> Service(string title, IReadOnlyList<int> path, List<(string From, string Label)> open)
        {
            var node = graph.Add(FlowNodeKind.Service, title, string.Empty, path);
            Connect(open, node);
            return [];
        }

        private List<(string From, string Label)> Menu(MenuBlock menu, IReadOnlyList<int> path, List<(string From, string Label)> open)
        {
            var node = graph.Add(FlowNodeKind.Menu, Loc.T(MapStr.FlowChoices), string.Join(" | ", menu.Options.Select(option => option.Label)), path, menu.Options.Count == 0 ? Loc.T(MapStr.FlowNoOptions) : null);
            Connect(open, node);
            var ends = new List<(string From, string Label)>();
            for (var i = 0; i < menu.Options.Count; i++)
            {
                var option = menu.Options[i];
                var optionPath = path.Concat([i]).ToList();
                var optionNode = graph.Add(FlowNodeKind.Option, option.Label, option.Condition is { } condition ? NpcScriptWriter.Condition(condition) : string.Empty, optionPath, option.Body.Count == 0 ? Loc.T(MapStr.FlowEmptyOption) : null);
                graph.Link(node, optionNode, string.Empty);
                ends.AddRange(Chain(option.Body, [(optionNode, string.Empty)], optionPath));
            }

            return ends;
        }

        private List<(string From, string Label)> Branch(IfBlock branch, IReadOnlyList<int> path, List<(string From, string Label)> open)
        {
            var node = graph.Add(FlowNodeKind.Condition, NpcScriptWriter.Condition(branch.Condition), string.Empty, path);
            Connect(open, node);
            var ends = new List<(string From, string Label)>();
            ends.AddRange(branch.Then.Count == 0 ? [(node, Loc.T(MapStr.FlowYes))] : Chain(branch.Then, [(node, Loc.T(MapStr.FlowYes))], path.Concat([0]).ToList()));
            ends.AddRange(branch.Else.Count == 0 ? [(node, Loc.T(MapStr.FlowNo))] : Chain(branch.Else, [(node, Loc.T(MapStr.FlowNo))], path.Concat([1]).ToList()));
            return ends;
        }

        private void Quest(QuestBlock block, IReadOnlyList<int> path, List<(string From, string Label)> open)
        {
            var quest = quests(block.QuestId);
            if (quest is null)
            {
                var missing = graph.Add(FlowNodeKind.Quest, block.QuestId.Length == 0 ? Loc.T(MapStr.FlowNoQuestChosen) : block.QuestId, string.Empty, path, Loc.F(MapStr.FlowQuestMissing, block.QuestId), block.QuestId);
                Connect(open, missing);
                return;
            }

            var node = graph.Add(FlowNodeKind.Quest, quest.Title, Loc.F(MapStr.FlowQuestDetail, quest.Steps.Count, quest.MinLevel), path, null, quest.Id);
            Connect(open, node);
            var previous = node;
            var label = Loc.T(MapStr.FlowAccept);
            for (var i = 0; i < quest.Steps.Count; i++)
            {
                var step = quest.Steps[i];
                var objectives = step.Kills.Select(kill => $"{kill.Label} x{kill.Count}").Concat(step.Items.Select(item => $"{item.Label} x{item.Count}"));
                var detail = string.Join(", ", objectives);
                var stepNode = graph.Add(FlowNodeKind.Step, Loc.F(MapStr.FlowStepTitle, i + 1, step.Title.Length > 0 ? step.Title : Excerpt(step.AssignText)), detail.Length > 0 ? detail : Loc.T(MapStr.FlowReturnToNpc), path, null, quest.Id);
                graph.Link(previous, stepNode, label);
                previous = stepNode;
                label = Loc.T(MapStr.FlowTurnIn);
            }

            var rewards = new List<string>();
            if (quest.Rewards.Money > 0) rewards.Add(Loc.F(MapStr.FlowMoney, quest.Rewards.Money));
            if (quest.Rewards.Exp > 0) rewards.Add(Loc.F(MapStr.FlowExp, quest.Rewards.Exp));
            if (quest.Rewards.TechniqueExp > 0) rewards.Add(Loc.F(MapStr.FlowTm, quest.Rewards.TechniqueExp));
            rewards.AddRange(quest.Rewards.Items.Select(item => (itemName(item.ItemId) ?? item.Label) + " x" + item.Count.ToString(CultureInfo.InvariantCulture)));
            var reward = graph.Add(FlowNodeKind.Reward, Loc.T(MapStr.FlowReward), string.Join(", ", rewards), path, null, quest.Id);
            graph.Link(previous, reward, Loc.T(MapStr.FlowTurnIn));
        }

        private static string Excerpt(string text)
        {
            var line = text.ReplaceLineEndings(" ").Trim();
            return line.Length <= 38 ? line : line[..37] + "...";
        }

        private string Describe(NpcBlock block) => block switch
        {
            GiveMoneyBlock give => Loc.F(MapStr.FlowGiveMoney, give.Amount),
            TakeMoneyBlock take => Loc.F(MapStr.FlowTakeMoney, take.Amount),
            GiveMyShopCashBlock cash => Loc.F(MapStr.FlowGiveMyShopCash, cash.Amount),
            TakeMyShopCashBlock cash => Loc.F(MapStr.FlowTakeMyShopCash, cash.Amount),
            GiveExpBlock exp => Loc.F(MapStr.FlowExp, exp.Amount),
            GiveTmBlock tm => Loc.F(MapStr.FlowTm, tm.Amount),
            GiveItemBlock item => Loc.F(MapStr.FlowGiveItem, itemName(item.ItemId) ?? item.ItemId.ToString(CultureInfo.InvariantCulture), item.Count),
            TakeItemBlock item => Loc.F(MapStr.FlowTakeItem, itemName(item.ItemId) ?? item.ItemId.ToString(CultureInfo.InvariantCulture), item.Count),
            SetQuestStateBlock state => Loc.F(MapStr.FlowQuestState, state.Quest, state.State),
            SetVariableBlock variable => $"{NpcScriptWriter.ScopeWord(variable.Scope)}.{variable.Name} = {variable.Value.ToString(CultureInfo.InvariantCulture)}",
            _ => string.Empty,
        };
    }
}
