using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using tPoseidon.Core.Net.Social;

namespace tPoseidon.Panel;

public static class GmSpawnPage
{
    public const int LargeSpawn = 20;
    public const int MostNpcLines = byte.MaxValue;

    public static Control Build(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var model = kit.Model;
        var place = new SpawnPlace(kit);

        var monster = GmPickers.Monster(model);
        var count = GmKit.Box(Loc.T(Str.GmPlayersPageCount), 70, "1");
        var radius = GmKit.Box(Loc.T(Str.GmSpawnPageRadius), 70, "0");
        var monstersSection = GmKit.Section(
            Loc.T(Str.GmSpawnPageMonsters),
            Loc.F(Str.GmSpawnPageMonsterTypesToTheyAppear, GameMasterFrames.FirstSummonableMonster, GameMasterFrames.LastSummonableMonster),
            monster,
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmSpawnPageHowManyTo), count),
                GmKit.Presets(count, ("1", "1"), ("5", "5"), ("10", "10"), ("20", "20")),
                GmKit.Field(Loc.T(Str.GmSpawnPageSpreadRadiusOneSpot), radius),
                GmKit.Presets(radius, ("0", "0"), ("100", "100"), ("300", "300"), ("600", "600")),
                kit.Tool(Loc.T(Str.GmSpawnPageSpawnMonsters), "spawn-monsters", checks =>
                {
                    var type = checks.Number(monster.Id, Loc.T(Str.GmSpawnPageTheMonsterType), GameMasterFrames.FirstSummonableMonster, GameMasterFrames.LastSummonableMonster);
                    return [type, checks.Number(count, Loc.T(Str.GmSpawnPageTheCount), 1, byte.MaxValue), checks.Number(radius, Loc.T(Str.GmSpawnPageTheRadius), 0, ushort.MaxValue), .. place.Arguments(checks)];
                }, arguments => int.Parse(arguments[1], CultureInfo.InvariantCulture) > LargeSpawn
                    ? new GmConfirm(Loc.F(Str.GmSpawnPageSpawnMonsters2, arguments[1]), Loc.T(Str.GmSpawnPageThatIsALotOf), Loc.T(Str.GmSpawnPageSpawn))
                    : null, primary: true)),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmSpawnPageSpawnWithTheOriginalOrder), "summon-monster", checks =>
                {
                    var type = checks.Number(monster.Id, Loc.T(Str.GmSpawnPageTheMonsterType), GameMasterFrames.FirstSummonableMonster, GameMasterFrames.LastSummonableMonster);
                    return [type, checks.Number(count, Loc.T(Str.GmSpawnPageTheCount), 1, byte.MaxValue), .. place.OriginalOrderArguments(checks)];
                })));

        var npc = GmPickers.Npc(model);
        var lines = GmKit.Lines(Loc.T(Str.GmSpawnPageLinesTheNpcKeepsOne));
        var npcSection = GmKit.Section(
            Loc.T(Str.GmSpawnPageNpcs),
            Loc.T(Str.GmSpawnPagePlacesAnNpcWhereYour),
            npc,
            lines,
            GmKit.Line(kit.Tool(Loc.T(Str.GmSpawnPagePlaceNpc), "summon-npc", checks =>
            {
                var type = checks.Number(npc.Id, Loc.T(Str.GmSpawnPageTheNpcType), 0, uint.MaxValue);
                var kept = (lines.Text ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
                checks.Require(kept.Count <= MostNpcLines, lines, Loc.F(Str.GmSpawnPageAnNpcKeepsAtMost, MostNpcLines));
                return [type, .. kept];
            }, primary: true)));

        var give = GmPickers.Item(model);
        var handOutSection = GmKit.Section(
            Loc.T(Str.GmSpawnPageNpcHandsOutAnItem),
            Loc.T(Str.GmSpawnPageLetsAnNpcOnYour),
            give,
            IssueLine(kit, give));

        var objectId = GmKit.Box(Loc.T(Str.GmSpawnPageObjectId), 110);
        var clearSection = GmKit.Section(
            Loc.T(Str.GmSpawnPageClear),
            Loc.T(Str.GmSpawnPageRemoveOnlyTheMonstersYour),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmSpawnPageRemoveOnlyTheMonstersI), "remove-my-monsters", _ => [], primary: true),
                kit.Tool(Loc.T(Str.GmSpawnPageRemoveEveryMonsterOnMy), "remove-monsters", _ => [],
                    _ => new GmConfirm(Loc.T(Str.GmSpawnPageRemoveEveryMonsterOnYour), Loc.T(Str.GmSpawnPageThisAlsoRemovesTheMap), Loc.T(Str.ChannelNewsPageRemove))),
                GmKit.Field(Loc.T(Str.GmSpawnPageObjectId), objectId),
                kit.Tool(Loc.T(Str.GmSpawnPageRemoveThisMonster), "remove-object", checks => [checks.Number(objectId, Loc.T(Str.GmSpawnPageTheObjectId), 1, ushort.MaxValue)])));
        return new GmTabs(
            null,
            new GmTab(Loc.T(Str.GmSpawnPageMonsters), place.Section, monstersSection),
            new GmTab(Loc.T(Str.GmSpawnPageClear), clearSection),
            new GmTab(Loc.T(Str.GmSpawnPageNpcs), npcSection),
            new GmTab(Loc.T(Str.GmSpawnPageNpcHandsOutAnItem), handOutSection));
    }

    private static WrapPanel IssueLine(GmKit kit, GmPicker item)
    {
        var npcObject = GmKit.Box(Loc.T(Str.GmSpawnPageNpcObjectId), 120);
        var times = GmKit.Box(Loc.T(Str.GmSpawnPageTimes), 80, "10");
        return GmKit.Line(
            GmKit.Field(Loc.T(Str.GmSpawnPageNpcObjectId), npcObject),
            GmKit.Field(Loc.T(Str.GmSpawnPageHowManyPlayers), times),
            kit.Tool(Loc.T(Str.GmSpawnPageLetTheNpcHandIt), "issue-item", checks =>
            {
                var npc = checks.Number(npcObject, Loc.T(Str.GmSpawnPageTheNpcObjectId), 1, ushort.MaxValue);
                var id = checks.Number(item.Id, Loc.T(Str.GmPlayersPageTheItemId), 0, uint.MaxValue);
                return [npc, id, checks.Number(times, Loc.T(Str.GmSpawnPageHowManyPlayers), 1, ushort.MaxValue)];
            }));
    }

    private sealed class SpawnPlace
    {
        private const int OnMap = 2;
        private const int AtCoordinates = 3;

        private readonly GmKit _kit;
        private readonly GmPicker _arrivalMap;
        private readonly GmPicker _coordinateMap;
        private readonly TextBox _x = GmKit.Box("X", 80);
        private readonly TextBox _y = GmKit.Box(Loc.T(Str.GmSpawnPageY), 80);
        private int _chosen;

        public SpawnPlace(GmKit kit)
        {
            _kit = kit;
            var model = kit.Model;
            _arrivalMap = GmPickers.Map(model);
            _coordinateMap = GmPickers.Map(model);
            var player = GmKit.Box(Loc.T(Str.GmAdminPagesCharacterName), 200);
            model.CharacterChosen += chosen => player.Text = chosen;
            var atGm = new TextBlock { Text = Loc.T(Str.GmSpawnPageSpawnsAppearWhereYourGm), Foreground = Tokens.TextSecondary, Margin = new Thickness(0, 0, 0, 6) };
            var nextToPlayer = new StackPanel { Spacing = 4 };
            nextToPlayer.Children.Add(new TextBlock { Text = Loc.T(Str.GmSpawnPageMovesYourGmNextTo), Foreground = Tokens.TextSecondary });
            nextToPlayer.Children.Add(GmKit.Line(
                GmKit.Field(Loc.T(Str.GmSpawnPagePlayer), player),
                kit.Tool(Loc.T(Str.GmSpawnPageMoveMyGmNextTo), "teleport", checks => [checks.Text(player, Loc.T(Str.GmAdminPagesTheCharacterName))], primary: true)));
            var onMap = new StackPanel { Spacing = 4 };
            onMap.Children.Add(new TextBlock { Text = Loc.T(Str.GmSpawnPageSpawnsAppearAtARandom), Foreground = Tokens.TextSecondary });
            onMap.Children.Add(_arrivalMap);
            var atCoordinates = new StackPanel { Spacing = 4 };
            atCoordinates.Children.Add(new TextBlock { Text = Loc.T(Str.GmSpawnPageSpawnsAppearAroundTheseCoordinates), Foreground = Tokens.TextSecondary });
            atCoordinates.Children.Add(_coordinateMap);
            atCoordinates.Children.Add(GmKit.Line(GmKit.Field("X", _x), GmKit.Field(Loc.T(Str.GmSpawnPageY), _y)));
            var places = new Control[] { atGm, nextToPlayer, onMap, atCoordinates };
            var labels = new[] { Loc.T(Str.GmSpawnPageWhereMyGmStands), Loc.T(Str.GmSpawnPageNextToAPlayer), Loc.T(Str.GmSpawnPageRandomSpotOnAMap), Loc.T(Str.GmSpawnPageAtCoordinates) };
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 0, 6) };
            var host = new ContentControl { Content = places[0] };
            for (var i = 0; i < labels.Length; i++)
            {
                var index = i;
                var chip = new ToggleButton { Content = labels[i], Height = 22, MinHeight = 0, Padding = new Thickness(10, 0), IsChecked = i == 0, VerticalContentAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary, FontSize = Tokens.FontSizeCaption };
                chip.Classes.Add("chip");
                chip.Click += (_, _) =>
                {
                    foreach (var other in chips.Children.OfType<ToggleButton>())
                    {
                        other.IsChecked = other == chip;
                    }

                    _chosen = index;
                    host.Content = places[index];
                };
                chips.Children.Add(chip);
            }

            Section = GmKit.Section(
                Loc.T(Str.GmSpawnPageWhere),
                Loc.T(Str.GmSpawnPageChooseWhereTheMonstersAppear),
                chips,
                host,
                GmKit.Line(kit.Tool(Loc.T(Str.GmSpawnPageWhereIsMyGmNow), "char-info", checks => [Gm(checks)])));
        }

        public Border Section { get; }

        public IReadOnlyList<string> Arguments(GmChecks checks) => _chosen switch
        {
            OnMap => [checks.Number(_arrivalMap.Id, Loc.T(Str.GmPlayersPageTheMapId), 1, 999)],
            AtCoordinates => [checks.Number(_coordinateMap.Id, Loc.T(Str.GmPlayersPageTheMapId), 0, 999), checks.Number(_x, "X", 0, ushort.MaxValue), checks.Number(_y, Loc.T(Str.GmSpawnPageY), 0, ushort.MaxValue)],
            _ => [],
        };

        public IReadOnlyList<string> OriginalOrderArguments(GmChecks checks)
        {
            checks.Require(_chosen != AtCoordinates, null, Loc.T(Str.GmSpawnPageTheOriginalOrderHasNo));
            return _chosen == OnMap ? [checks.Number(_arrivalMap.Id, Loc.T(Str.GmPlayersPageTheMapId), 1, 999)] : [];
        }

        private string Gm(GmChecks checks)
        {
            checks.Require(_kit.Model.GameMaster is not null, null, Loc.T(Str.GmPlayersPageConnectFirstYourGmCharacter));
            return _kit.Model.GameMaster ?? "";
        }
    }
}
