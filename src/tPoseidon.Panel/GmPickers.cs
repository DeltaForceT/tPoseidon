using System.Globalization;
using Avalonia.Controls;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public static class GmPickers
{
    public static string AnyCategory => Loc.T(Str.GmPickersAnyCategory);
    public static string AnyTable => Loc.T(Str.GmPickersAnyTable);
    public static string AnyMap => Loc.T(Str.GmPickersAnyMap);
    public static string MyCampCategory => Loc.T(Str.GmBlocksPageMyCamp);

    public static GmPicker Map(GmModel model, string? idLabel = null) =>
        new(model, Loc.T(Str.GmPickersSearchMaps), idLabel ?? Loc.T(Str.GmPickersMapId), (catalog, text) => catalog.FindMaps(text).Select(map => new GmPick(Text(map.Id), $"{map.Name} ({map.Id})")), false);

    public static GmPicker Npc(GmModel model) =>
        new(model, Loc.T(Str.GmPickersSearchNpcs), Loc.T(Str.GmPickersNpcType), (catalog, text) => catalog.FindNpcs(text).Select(npc => new GmPick(Text(npc.Type), Loc.F(Str.GmPickersType, npc.Name, npc.Type), Sprite(npc.Picture))), true);

    public static GmPicker Skill(GmModel model) =>
        new(model, Loc.T(Str.GmPickersSearchSkills), Loc.T(Str.GmPickersSkillId), (catalog, text) => catalog.FindSkills(text).Select(skill => new GmPick(Text(skill.Id), Loc.F(Str.GmPickersUpToLevel, skill.Name, skill.Id, skill.MaxLevel), SkillIcon(skill))), true);

    public static GmPicker Item(GmModel model)
    {
        var category = GmKit.Choice(new[] { AnyCategory }.Concat(ItemCategories.All.Select(entry => entry.Name)), 150);
        var table = GmKit.Choice(new[] { AnyTable }.Concat(ItemNames.Tables), 130);
        GmPicker? picker = null;
        picker = new GmPicker(
            model,
            Loc.T(Str.GmPickersSearchItems),
            Loc.T(Str.GmPickersItemId),
            (catalog, text) => catalog
                .FindItems(
                    text,
                    table.SelectedIndex > 0 ? ItemNames.Tables[table.SelectedIndex - 1] : null,
                    category.SelectedIndex > 0 ? ItemCategories.All[category.SelectedIndex - 1].Id : null)
                .Select(item => new GmPick(Text(item.Id), $"{item.Name} · {item.Id} · {item.Table}", Icon(item.Definition), () => catalog.DescribeItem(item))),
            true,
            GmKit.Field(Loc.T(Str.GmPickersCategory), category),
            GmKit.Field(Loc.T(Str.GmPickersGameDataTable), table));
        category.SelectionChanged += (_, _) => picker.Restart();
        table.SelectionChanged += (_, _) => picker.Restart();
        return picker;
    }

    public static GmGiveItemPicker GiveItem(GmModel model)
    {
        var category = GmKit.Choice(new[] { AnyCategory }.Concat(ItemCategories.All.Select(entry => entry.Name)).Append(MyCampCategory), 150);
        var table = GmKit.Choice(new[] { AnyTable }.Concat(ItemNames.Tables), 130);
        bool Camp() => category.SelectedIndex == ItemCategories.All.Count + 1;
        GmPicker? picker = null;
        picker = new GmPicker(
            model,
            Loc.T(Str.GmPickersSearchItems),
            Loc.T(Str.GmPickersItemId),
            (catalog, text) => Camp()
                ? catalog.FindCampItems(text).Select(item => new GmPick(Text(item.Id), Loc.F(Str.GmPickersMyCamp, item.Name, item.Id), CampIcon(item), () => ItemDetailBuilder.Build(item)))
                : catalog
                    .FindItems(
                        text,
                        table.SelectedIndex > 0 ? ItemNames.Tables[table.SelectedIndex - 1] : null,
                        category.SelectedIndex > 0 ? ItemCategories.All[category.SelectedIndex - 1].Id : null)
                    .Select(item => new GmPick(Text(item.Id), $"{item.Name} · {item.Id} · {item.Table}", Icon(item.Definition), () => catalog.DescribeItem(item))),
            true,
            GmKit.Field(Loc.T(Str.GmPickersCategory), category),
            GmKit.Field(Loc.T(Str.GmPickersGameDataTable), table));
        var result = new GmGiveItemPicker(picker, Camp);
        category.SelectionChanged += (_, _) =>
        {
            table.IsEnabled = !Camp();
            picker.Restart();
            result.RaiseCampChanged();
        };
        table.SelectionChanged += (_, _) => picker.Restart();
        return result;
    }

    public static GmPicker Monster(GmModel model)
    {
        var minimum = GmKit.Box(Loc.T(Str.GmPickersFrom), 56, "1");
        var maximum = GmKit.Box(Loc.T(Str.GmPickersTo), 56, "999");
        var map = new ComboBox { Height = 22, MinHeight = 0, Width = 190, FontSize = Tokens.FontSizeBody, ItemsSource = new[] { AnyMap }, SelectedIndex = 0 };
        IReadOnlyList<CatalogMap> maps = [];
        GmPicker? picker = null;
        picker = new GmPicker(
            model,
            Loc.T(Str.GmPickersSearchMonsters),
            Loc.T(Str.GmPickersMonsterType),
            (catalog, text) =>
            {
                if (maps.Count == 0 && catalog.Maps.Count > 0)
                {
                    maps = catalog.Maps.Where(entry => entry.Monsters.Count > 0).OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToList();
                    map.ItemsSource = new[] { AnyMap }.Concat(maps.Select(entry => $"{entry.Name} ({entry.Id})")).ToList();
                    map.SelectedIndex = 0;
                }

                var low = int.TryParse(minimum.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var from) ? from : int.MinValue;
                var high = int.TryParse(maximum.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var to) ? to : int.MaxValue;
                ushort? onMap = map.SelectedIndex > 0 && map.SelectedIndex <= maps.Count ? maps[map.SelectedIndex - 1].Id : null;
                return catalog.FindMonsters(text, low, high, onMap)
                    .Select(monster => new GmPick(Text(monster.Type), Loc.F(Str.GmPickersLvType, monster.Name, monster.Level, (monster.Boss ? Loc.T(Str.GmPickersBoss) : ""), monster.Type), Sprite(monster.Picture)));
            },
            true,
            GmKit.Field(Loc.T(Str.GmPickersLevel), Range(minimum, maximum)),
            GmKit.Field(Loc.T(Str.GmPickersLivesOn), map));
        minimum.TextChanged += (_, _) => picker.Restart();
        maximum.TextChanged += (_, _) => picker.Restart();
        map.SelectionChanged += (_, _) => picker.Restart();
        return picker;
    }

    public static GmArt? Icon(ItemParamEntry definition) =>
        definition.InventoryFile.Length == 0 || definition.InventoryBundle < 0 ? null : GmArt.Icon(definition.InventoryFile, definition.InventoryBundle);

    public static GmArt? CampIcon(MyCampItemEntry item) =>
        item.IconFile.Length == 0 || item.IconBundle < 0 ? null : GmArt.Icon(item.IconFile, item.IconBundle);

    private static GmArt? SkillIcon(CatalogSkill skill) =>
        skill.IconFile.Length == 0 || skill.IconBundle < 0 ? null : GmArt.Icon(skill.IconFile, skill.IconBundle);

    public static GmArt? Sprite(string file) => file.Length == 0 ? null : GmArt.Sprite(file);

    private static StackPanel Range(TextBox minimum, TextBox maximum)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4 };
        row.Children.Add(minimum);
        row.Children.Add(new TextBlock { Text = Loc.T(Str.GmPickersTo), Foreground = Tokens.TextMuted, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        row.Children.Add(maximum);
        return row;
    }

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}

public sealed class GmGiveItemPicker(GmPicker picker, Func<bool> camp)
{
    public GmPicker Picker { get; } = picker;

    public bool Camp => camp();

    public event Action<bool>? CampChanged;

    public void RaiseCampChanged() => CampChanged?.Invoke(camp());
}
