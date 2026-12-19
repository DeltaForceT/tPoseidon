using System.Text;
using tPoseidon.Core.Game.Scripting;
using tPoseidon.Core.Game.Scripting.Compile;
using tPoseidon.Core.Game.Scripting.Host;
using tPoseidon.Core.Game.Scripting.Lang;
using tPoseidon.Core.Game.Scripting.Library;
using tPoseidon.Core.Game.Scripting.Vm;

namespace tPoseidon.Core.MapEdit.Scripts;

public enum PreviewKind
{
    Next,
    Menu,
    Close,
    End,
    Fallback,
    Window,
    Error,
}

public enum PreviewEffectKind
{
    GiveMoney,
    TakeMoney,
    GiveMyShopCash,
    TakeMyShopCash,
    GiveExp,
    GiveTm,
    GiveItem,
    TakeItem,
    QuestState,
    Variable,
    Warp,
    Function,
    Shop,
    Tell,
}

public sealed record PreviewEffect(PreviewEffectKind Kind, long First, long Second, long Third, string Text);

public sealed record PreviewPage(string Text, PreviewKind Kind, IReadOnlyList<string> Options, IReadOnlyList<PreviewEffect> Effects, string Error);

public sealed record PreviewSample(string PlayerName, long Level, long Money, bool HasItems)
{
    public static readonly PreviewSample Default = new("Player", 50, 100000, false);
}

public sealed class PreviewWorld
{
    public long Level { get; set; } = 50;

    public long Money { get; set; } = 100000;

    public long MyShopCash { get; set; } = 1000;

    public bool AllItems { get; set; }

    public Dictionary<long, long> Items { get; } = [];

    public HashSet<long> BlockedGrants { get; } = [];

    public Dictionary<(VariableScope Scope, string Name), ScriptValue> Variables { get; } = [];

    public static PreviewWorld From(PreviewSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new PreviewWorld { Level = sample.Level, Money = sample.Money, AllItems = sample.HasItems };
    }

    public PreviewWorld Clone()
    {
        var copy = new PreviewWorld { Level = Level, Money = Money, MyShopCash = MyShopCash, AllItems = AllItems };
        foreach (var (key, value) in Items) copy.Items[key] = value;
        copy.BlockedGrants.UnionWith(BlockedGrants);
        foreach (var (key, value) in Variables) copy.Variables[key] = value;
        return copy;
    }

    public long ItemCount(long itemId) => Items.TryGetValue(itemId, out var count) ? count : AllItems ? DialoguePreviewSession.HeldItemCount : 0;

    public long QuestState(string quest) => Variables.TryGetValue((VariableScope.Character, Builtins.QuestVariablePrefix + quest), out var value) ? value.Number : 0;

    public long Variable(string name) => Variables.TryGetValue((VariableScope.Character, name), out var value) ? value.Number : 0;
}

public static class QuestSimulator
{
    public static PreviewWorld Kill(IReadOnlyList<ScriptSource> sources, PreviewWorld world, long monsterId, PreviewSample? sample = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(world);
        var load = ScriptLoader.Load(sources);
        var next = world.Clone();
        var host = new DialoguePreviewSession.PreviewHost(sample ?? PreviewSample.Default, next);
        foreach (var routine in load.Library.EventsFor(EventKind.MonsterKill, monsterId).ToList())
        {
            var machine = new ScriptMachine(routine, load.Library.FindFunction);
            machine.Start(host);
        }

        return next;
    }
}

public sealed class DialoguePreviewSession
{
    public const string LineJoin = " ";
    public const int MaximumOptions = 20;
    public const int HeldItemCount = 999;

    private readonly Routine? _routine;
    private readonly ScriptLibrary _library;
    private readonly List<int> _choices = [];
    private readonly string _loadError;
    private readonly PreviewWorld _start;

    public DialoguePreviewSession(string scriptText, PreviewSample? sample = null, IReadOnlyList<ScriptSource>? extras = null, PreviewWorld? world = null)
    {
        ArgumentNullException.ThrowIfNull(scriptText);
        Sample = sample ?? PreviewSample.Default;
        _start = world ?? PreviewWorld.From(Sample);
        ResultingWorld = _start;
        var load = ScriptLoader.Load([new ScriptSource(NpcScriptCheck.SourceName, scriptText), .. extras ?? []]);
        _library = load.Library;
        var ownErrors = load.Errors.Where(error => error.StartsWith(NpcScriptCheck.SourceName + ":", StringComparison.Ordinal)).ToList();
        _loadError = ownErrors.Count > 0 ? ownErrors[0] : string.Empty;
        if (ownErrors.Count == 0)
        {
            var compiled = ScriptCompiler.Compile(NpcScriptCheck.SourceName, scriptText);
            _routine = compiled.Npcs.Count > 0 ? compiled.Npcs[0].Talk : compiled.Overrides.Count > 0 ? compiled.Overrides[0].Talk : null;
        }
        Current = Replay();
    }

    public PreviewSample Sample { get; }

    public PreviewWorld ResultingWorld { get; private set; }

    public PreviewPage Current { get; private set; }

    public IReadOnlyList<int> Choices => _choices;

    public bool CanGoBack => _choices.Count > 0;

    public void Restart()
    {
        _choices.Clear();
        Current = Replay();
    }

    public void Back()
    {
        if (_choices.Count == 0) return;
        _choices.RemoveAt(_choices.Count - 1);
        Current = Replay();
    }

    public void Advance()
    {
        if (Current.Kind != PreviewKind.Next) return;
        _choices.Add(0);
        Current = Replay();
    }

    public void Choose(int optionIndex)
    {
        if (Current.Kind != PreviewKind.Menu || optionIndex < 0 || optionIndex >= Current.Options.Count) return;
        _choices.Add(optionIndex);
        Current = Replay();
    }

    private PreviewPage Replay()
    {
        if (_routine is null) return Failure(_loadError);
        var world = _start.Clone();
        var host = new PreviewHost(Sample, world);
        try
        {
            var machine = new ScriptMachine(_routine, _library.FindFunction);
            var result = machine.Start(host);
            foreach (var choice in _choices)
            {
                host.ClearEffects();
                result = result.State switch
                {
                    RunState.AwaitingNext => machine.Continue(host),
                    RunState.AwaitingMenu => machine.Choose(host, choice + 1),
                    _ => result,
                };
            }

            ResultingWorld = world;
            return ToPage(result, host);
        }
        catch (ScriptRuntimeException exception)
        {
            return Failure(exception.Message);
        }
    }

    private static PreviewPage Failure(string message) => new(string.Empty, PreviewKind.Error, [], [], message);

    private static PreviewPage ToPage(RunResult result, PreviewHost host)
    {
        if (host.CloseRequested) return new PreviewPage(string.Empty, PreviewKind.Window, [], host.Effects, string.Empty);
        if (result.State == RunState.Fallback) return new PreviewPage(string.Empty, PreviewKind.Fallback, [], host.Effects, string.Empty);
        if (result.Page is not { } page) return new PreviewPage(string.Empty, PreviewKind.End, [], host.Effects, string.Empty);
        var text = string.Join(LineJoin, page.Lines.Select(Clean));
        var kind = page.Kind switch
        {
            PageKind.Next => PreviewKind.Next,
            PageKind.Menu => PreviewKind.Menu,
            _ => PreviewKind.Close,
        };
        var options = page.Kind == PageKind.Menu ? page.Options.Select(Clean).ToList() : [];
        if (options.Count > MaximumOptions) return Failure(Loc.F(MapStr.ErrorTooManyOptions, MaximumOptions));
        return new PreviewPage(text, kind, options, host.Effects, string.Empty);
    }

    private static string Clean(string text)
    {
        var cleaned = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\\' or '\r') continue;
            cleaned.Append(char.IsControl(c) ? '?' : c);
        }

        return cleaned.ToString();
    }

    internal sealed class PreviewHost(PreviewSample sample, PreviewWorld world) : ScriptHostBase
    {
        private readonly List<PreviewEffect> _effects = [];

        public bool CloseRequested { get; private set; }

        public IReadOnlyList<PreviewEffect> Effects => _effects.ToList();

        public void ClearEffects() => _effects.Clear();

        public override bool HasPlayer => true;

        public override string PlayerName => sample.PlayerName;

        public override long Level => world.Level;

        public override long TechniqueLevel => 1;

        public override long JobTier => 1;

        public override long JobType => 1;

        public override long CharacterClass => 1;

        public override long Money => world.Money;

        public override long Experience => 0;

        public override long MapId => 1;

        public override long PositionX => 0;

        public override long PositionY => 0;

        public override bool IsGameMaster => false;

        public override long OnlinePlayers => 1;

        public override ScriptValue GetVariable(VariableScope scope, string name) =>
            world.Variables.TryGetValue((scope, name), out var value) ? value : ScriptValue.Zero;

        public override void SetVariable(VariableScope scope, string name, ScriptValue value)
        {
            world.Variables[(scope, name)] = value;
            if (scope == VariableScope.Character && name.StartsWith(Builtins.QuestVariablePrefix, StringComparison.Ordinal))
            {
                _effects.Add(new PreviewEffect(PreviewEffectKind.QuestState, value.Number, 0, 0, name[Builtins.QuestVariablePrefix.Length..]));
            }
            else
            {
                _effects.Add(new PreviewEffect(PreviewEffectKind.Variable, value.Number, 0, 0, NpcScriptWriter.ScopeWord(scope) + "." + name));
            }
        }

        public override long CountItem(long itemId) => world.ItemCount(itemId);

        public override bool GiveItem(long itemId, long count)
        {
            if (world.BlockedGrants.Contains(itemId)) return false;
            world.Items[itemId] = world.ItemCount(itemId) + count;
            _effects.Add(new PreviewEffect(PreviewEffectKind.GiveItem, itemId, count, 0, string.Empty));
            return true;
        }

        public override bool TakeItem(long itemId, long count)
        {
            var held = world.ItemCount(itemId);
            if (held < count) return false;
            world.Items[itemId] = held - count;
            _effects.Add(new PreviewEffect(PreviewEffectKind.TakeItem, itemId, count, 0, string.Empty));
            return true;
        }

        public override void GiveMoney(long amount)
        {
            world.Money += amount;
            _effects.Add(new PreviewEffect(PreviewEffectKind.GiveMoney, amount, 0, 0, string.Empty));
        }

        public override bool TakeMoney(long amount)
        {
            if (world.Money < amount) return false;
            world.Money -= amount;
            _effects.Add(new PreviewEffect(PreviewEffectKind.TakeMoney, amount, 0, 0, string.Empty));
            return true;
        }

        public override void GiveMyShopCash(long amount)
        {
            world.MyShopCash += amount;
            _effects.Add(new PreviewEffect(PreviewEffectKind.GiveMyShopCash, amount, 0, 0, string.Empty));
        }

        public override void TakeMyShopCash(long amount)
        {
            var taken = Math.Min(amount, world.MyShopCash);
            world.MyShopCash -= taken;
            _effects.Add(new PreviewEffect(PreviewEffectKind.TakeMyShopCash, taken, 0, 0, string.Empty));
        }

        public override void GiveExperience(long amount) => _effects.Add(new PreviewEffect(PreviewEffectKind.GiveExp, amount, 0, 0, string.Empty));

        public override void GiveTechniqueExperience(long amount) => _effects.Add(new PreviewEffect(PreviewEffectKind.GiveTm, amount, 0, 0, string.Empty));

        public override void Warp(long mapId, long x, long y)
        {
            _effects.Add(new PreviewEffect(PreviewEffectKind.Warp, mapId, x, y, string.Empty));
            CloseRequested = true;
        }

        public override bool QuestActive(long questId) => false;

        public override bool QuestDone(long questId) => false;

        public override void Tell(string text) => _effects.Add(new PreviewEffect(PreviewEffectKind.Tell, 0, 0, 0, text));

        public override void RunNpcFunction(long functionId, string? table)
        {
            _effects.Add(new PreviewEffect(PreviewEffectKind.Function, functionId, 0, 0, table ?? string.Empty));
            CloseRequested = true;
        }

        public override void OpenShop(long npcType)
        {
            _effects.Add(new PreviewEffect(PreviewEffectKind.Shop, npcType, 0, 0, string.Empty));
            CloseRequested = true;
        }
    }
}
