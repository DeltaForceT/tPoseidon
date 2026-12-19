using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.MapEdit;
using tPoseidon.Core.MapEdit.Quests;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Panel;

public sealed class QuestPlaytestView : Border
{
    private readonly Func<QuestPlaytest> _create;
    private readonly Func<QuestDefinition> _quest;
    private readonly Func<long, string?> _itemName;
    private readonly TextBlock _page = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextPrimary, FontSize = Tokens.FontSizeBody + 1, MinHeight = 40 };
    private readonly TextBlock _state = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _effects = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Success, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _options = new() { Spacing = 3 };
    private readonly WrapPanel _actions = new();
    private readonly Button _talk = GmKit.Plain(Loc.T(MapStr.QuestPlayTalk), primary: true);
    private readonly Button _reset = GmKit.Plain(Loc.T(MapStr.QuestPlayReset));
    private readonly Button _next = GmKit.Plain(Loc.T(MapStr.QuestPlayNext));
    private readonly TextBox _level = GmKit.Box(string.Empty, 56);
    private QuestPlaytest _play;

    public QuestPlaytestView(Func<QuestPlaytest> create, Func<QuestDefinition> quest, Func<long, string?> itemName)
    {
        _itemName = itemName ?? throw new ArgumentNullException(nameof(itemName));
        _create = create ?? throw new ArgumentNullException(nameof(create));
        _quest = quest ?? throw new ArgumentNullException(nameof(quest));
        _play = create();
        Background = Tokens.Surface1;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(8, 6);
        _level.Text = _play.World.Level.ToString(CultureInfo.InvariantCulture);
        _level.TextChanged += (_, _) =>
        {
            if (long.TryParse(_level.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var level)) _play.SetLevel(level);
        };
        _talk.Click += (_, _) =>
        {
            _play.Talk();
            Render();
        };
        _next.Click += (_, _) =>
        {
            _play.Advance();
            Render();
        };
        _reset.Click += (_, _) =>
        {
            Restart();
        };
        var head = new TextBlock { Text = Loc.T(MapStr.QuestPlaytestHeading), FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent, FontSize = Tokens.FontSizeCaption };
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(head);
        stack.Children.Add(GmKit.Hint(Loc.T(MapStr.QuestPlaytestHint)));
        stack.Children.Add(GmKit.Line(new TextBlock { Text = Loc.T(MapStr.QuestPlayLevel), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) }, _level, _talk, _reset));
        stack.Children.Add(new Border { Background = Tokens.Surface0, BorderBrush = Tokens.FrameShade, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(8, 6), Child = new StackPanel { Spacing = 4, Children = { _page, _effects, _options, _next } } });
        stack.Children.Add(_state);
        stack.Children.Add(_actions);
        Child = stack;
        Render();
    }

    public QuestPlaytest Play => _play;

    public string PageText => _page.Text ?? string.Empty;

    public string StateText => _state.Text ?? string.Empty;

    public string EffectsText => _effects.Text ?? string.Empty;

    public Button TalkButton => _talk;

    public Button NextButton => _next;

    public Button ResetButton => _reset;

    public TextBox LevelBox => _level;

    public IReadOnlyList<Button> OptionButtons => _options.Children.OfType<Button>().ToList();

    public IReadOnlyList<Button> ActionButtons => _actions.Children.OfType<Button>().ToList();

    public void Restart()
    {
        _play = _create();
        if (long.TryParse(_level.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var level)) _play.SetLevel(level);
        Render();
    }

    public void Render()
    {
        var quest = _quest();
        var current = _play.Current;
        _page.Text = current is null ? string.Empty : current.Kind == PreviewKind.Error ? current.Error : current.Text;
        _effects.Text = current is null ? string.Empty : string.Join("; ", current.Effects.Select(effect => Describe(effect, _itemName)).Where(text => text.Length > 0));
        _options.Children.Clear();
        _next.IsVisible = current is { Kind: PreviewKind.Next };
        if (current is { Kind: PreviewKind.Menu })
        {
            for (var i = 0; i < current.Options.Count; i++)
            {
                var index = i;
                var option = GmKit.Plain(current.Options[i]);
                option.HorizontalAlignment = HorizontalAlignment.Stretch;
                option.Click += (_, _) =>
                {
                    _play.Choose(index);
                    Render();
                };
                _options.Children.Add(option);
            }
        }

        var counters = quest.Steps.SelectMany((step, index) => step.Kills.Select(kill => $"{kill.Label} {_play.Counter(index + 1, kill.MonsterId)}/{kill.Count}"));
        _state.Text = Loc.F(MapStr.QuestPlayState, _play.State) + (counters.Any() ? "  " + string.Join("  ", counters) : string.Empty);
        _actions.Children.Clear();
        foreach (var kill in quest.AllKills.GroupBy(kill => kill.MonsterId).Select(group => group.First()))
        {
            var id = kill.MonsterId;
            var button = GmKit.Plain(Loc.F(MapStr.QuestPlayKill, kill.Label));
            button.Click += (_, _) =>
            {
                _play.Kill(id);
                Render();
            };
            _actions.Children.Add(button);
        }

        foreach (var item in quest.AllItems.GroupBy(item => item.ItemId).Select(group => group.First()))
        {
            var id = item.ItemId;
            var count = quest.AllItems.Where(other => other.ItemId == id).Max(other => other.Count);
            var button = GmKit.Plain(Loc.F(MapStr.QuestPlayItems, item.Label, count));
            button.Click += (_, _) =>
            {
                _play.SetItems(id, count);
                Render();
            };
            _actions.Children.Add(button);
        }
    }

    private static string Describe(PreviewEffect effect, Func<long, string?> itemName) => effect.Kind switch
    {
        PreviewEffectKind.GiveMoney => Loc.F(MapStr.FlowGiveMoney, effect.First),
        PreviewEffectKind.GiveMyShopCash => Loc.F(MapStr.FlowGiveMyShopCash, effect.First),
        PreviewEffectKind.TakeMyShopCash => Loc.F(MapStr.FlowTakeMyShopCash, effect.First),
        PreviewEffectKind.GiveExp => Loc.F(MapStr.FlowExp, effect.First),
        PreviewEffectKind.GiveTm => Loc.F(MapStr.FlowTm, effect.First),
        PreviewEffectKind.GiveItem => Loc.F(MapStr.FlowGiveItem, itemName(effect.First) ?? effect.First.ToString(CultureInfo.InvariantCulture), effect.Second),
        PreviewEffectKind.TakeItem => Loc.F(MapStr.FlowTakeItem, itemName(effect.First) ?? effect.First.ToString(CultureInfo.InvariantCulture), effect.Second),
        PreviewEffectKind.QuestState => Loc.F(MapStr.FlowQuestState, effect.Text, effect.First),
        _ => string.Empty,
    };
}
