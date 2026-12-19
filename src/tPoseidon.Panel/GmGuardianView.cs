using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Game.Guardian;
using tPoseidon.Hosting.GameMaster;
using tPoseidon.Ui;

namespace tPoseidon.Panel;

public sealed class GmGuardianView : UserControl
{
    public const string Command = "give-guardian";
    public const string RemoveCommand = "remove-guardian";

    private static readonly Str[] GroupNames = [Str.GmGuardianPower, Str.GmGuardianMagic, Str.GmGuardianSense, Str.GmGuardianCharm];

    private readonly GmKit _kit;
    private readonly GuardianGiftCatalog _catalog;
    private readonly IReadOnlyList<GuardianGiftKind> _kinds;
    private readonly IReadOnlyList<GuardianGiftGrade> _grades;
    private readonly TextBox _who;
    private readonly ComboBox _guardian;
    private readonly ComboBox _grade;
    private readonly TextBox _points = GmKit.Box(Loc.T(Str.GmGuardianSkillPoints), 90, "0");
    private readonly GmPicker _skill;
    private readonly TextBox _level = GmKit.Box(Loc.T(Str.GmPickersLevel), 70, "1");
    private readonly ListBox _skillList = new() { Height = 110, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody };
    private readonly List<GuardianGiftSkill> _skills = [];
    private readonly ComboBox[] _runes = new ComboBox[GuardianGiftRules.RuneSlotCount];
    private readonly List<int?>[] _runeIds = new List<int?>[GuardianGiftRules.RuneSlotCount];
    private readonly TextBox _slot = GmKit.Box(Loc.T(Str.GmGuardianSlot), 70, "1");
    private readonly TextBlock _status = GmKit.Hint(string.Empty);

    public GmGuardianView(GmKit kit, GuardianGiftCatalog catalog, string character)
    {
        ArgumentNullException.ThrowIfNull(kit);
        ArgumentNullException.ThrowIfNull(catalog);
        _kit = kit;
        _catalog = catalog;
        _kinds = _catalog.Kinds;
        _grades = _catalog.Grades;
        _who = GmKit.Box(Loc.T(Str.GmPlayersPagePartOfACharacterOr), 240, character);
        _guardian = GmKit.Choice(_kinds.Select(kind => Loc.F(Str.GmGuardianKindName, kind.Name, kind.Type)), 220);
        _grade = GmKit.Choice(new[] { Loc.T(Str.GmGuardianPlain) }.Concat(_grades.Select(grade => grade.Title)), 200);
        _skill = new GmPicker(
            kit.Model,
            Loc.T(Str.GmGuardianSearchSkills),
            Loc.T(Str.GmPickersSkillId),
            (_, text) => _catalog.Cards
                .Where(card => text.Length == 0 || card.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || card.SkillId.ToString(CultureInfo.InvariantCulture).StartsWith(text, StringComparison.Ordinal))
                .Select(card => new GmPick(card.SkillId.ToString(CultureInfo.InvariantCulture), Loc.F(Str.GmGuardianSkillRow, card.Name, card.SkillId, GroupName(card.Group)))),
            false);
        for (var slot = 0; slot < _runes.Length; slot++)
        {
            _runes[slot] = GmKit.Choice(Array.Empty<string>(), 300);
            _runeIds[slot] = [];
        }

        _guardian.SelectionChanged += (_, _) => RefreshRunes();
        RefreshRunes();

        var addSkill = GmKit.Plain(Loc.T(Str.GmGuardianAddSkill));
        addSkill.Click += (_, _) => AddSkill();
        var removeSkill = GmKit.Plain(Loc.T(Str.GmGuardianRemoveSkill));
        removeSkill.Click += (_, _) => RemoveSkill();
        var give = _kit.Tool(Loc.T(Str.GmGuardianGive), Command, Arguments, null, Done, primary: true);
        var remove = _kit.Tool(Loc.T(Str.GmGuardianRemove), RemoveCommand, RemoveArguments,
            arguments => new GmConfirm(Loc.F(Str.GmGuardianRemoveConfirm, arguments[0], arguments[1]), Loc.T(Str.GmGuardianRemoveDetail), Loc.T(Str.GmGuardianRemove)), Done);

        var body = new StackPanel { Spacing = 8, Margin = new Thickness(14) };
        body.Children.Add(GmKit.Hint(Loc.T(Str.GmGuardianHint)));
        body.Children.Add(GmKit.Section(
            Loc.T(Str.GmGuardianWho),
            null,
            GmKit.Line(GmKit.Field(Loc.T(Str.GmAdminPagesCharacter), _who), GmKit.Field(Loc.T(Str.GmGuardianGuardian), _guardian), GmKit.Field(Loc.T(Str.GmGuardianGrade), _grade), GmKit.Field(Loc.T(Str.GmGuardianSkillPoints), _points))));
        body.Children.Add(GmKit.Section(
            Loc.T(Str.GmGuardianSkills),
            Loc.F(Str.GmGuardianSkillsHint, GuardianGiftRules.SkillLimit),
            _skill,
            GmKit.Line(GmKit.Field(Loc.T(Str.GmPickersLevel), _level), addSkill, removeSkill),
            _skillList));
        var runeRows = new List<Control>();
        for (var slot = 0; slot < _runes.Length; slot++)
        {
            runeRows.Add(GmKit.Field(Loc.F(Str.GmGuardianRuneSlot, slot + 1), _runes[slot]));
        }

        body.Children.Add(GmKit.Section(Loc.T(Str.GmGuardianRunes), Loc.T(Str.GmGuardianRunesHint), GmKit.Line([.. runeRows])));
        body.Children.Add(GmKit.Line(give));
        body.Children.Add(GmKit.Section(
            Loc.T(Str.GmGuardianRemoveTitle),
            Loc.T(Str.GmGuardianRemoveHint),
            GmKit.Line(GmKit.Field(Loc.T(Str.GmGuardianSlot), _slot), remove)));
        body.Children.Add(_status);
        Content = body;
    }

    public TextBox Who => _who;

    public TextBox Slot => _slot;

    public ComboBox Guardian => _guardian;

    public ComboBox Grade => _grade;

    public TextBox Points => _points;

    public GmPicker SkillPicker => _skill;

    public TextBox Level => _level;

    public IReadOnlyList<GuardianGiftSkill> Skills => _skills;

    public IReadOnlyList<ComboBox> Runes => _runes;

    public string Status => _status.Text ?? string.Empty;

    public bool AddSkill()
    {
        if (!int.TryParse(_skill.Id.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || _catalog.CardOf(id) is null)
        {
            _status.Text = Loc.T(Str.GmGuardianPickASkill);
            return false;
        }

        if (!short.TryParse(_level.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var level) || level < 1 || level > GuardianCardRules.MaxLevel)
        {
            _status.Text = Loc.F(Str.GmKitMustBeAWholeNumber, Loc.T(Str.GmPickersLevel), 1, GuardianCardRules.MaxLevel);
            return false;
        }

        var held = _skills.FindIndex(skill => skill.SkillId == id);
        if (held < 0 && _skills.Count >= GuardianGiftRules.SkillLimit)
        {
            _status.Text = Loc.F(Str.GmGuardianTooManySkills, GuardianGiftRules.SkillLimit);
            return false;
        }

        if (held >= 0) _skills[held] = new GuardianGiftSkill(id, level);
        else _skills.Add(new GuardianGiftSkill(id, level));
        ShowSkills();
        _status.Text = string.Empty;
        return true;
    }

    public bool RemoveSkill()
    {
        if (_skillList.SelectedIndex < 0 || _skillList.SelectedIndex >= _skills.Count) return false;
        _skills.RemoveAt(_skillList.SelectedIndex);
        ShowSkills();
        return true;
    }

    public IReadOnlyList<string> Arguments(GmChecks checks)
    {
        var who = checks.Text(_who, Loc.T(Str.GmAdminPagesTheCharacterName));
        checks.Require(_guardian.SelectedIndex >= 0 && _guardian.SelectedIndex < _kinds.Count, null, Loc.T(Str.GmGuardianPickAGuardian));
        var points = checks.Number(_points, Loc.T(Str.GmGuardianSkillPoints), 0, GuardianGiftRules.SkillPointMax);
        if (!checks.Ok) return [];
        var rare = _grade.SelectedIndex <= 0 ? GuardianGiftRules.PlainGrade : _grades[_grade.SelectedIndex - 1].RareType;
        var arguments = new List<string>
        {
            who,
            _kinds[_guardian.SelectedIndex].Type.ToString(CultureInfo.InvariantCulture),
            rare.ToString(CultureInfo.InvariantCulture),
            points,
        };
        arguments.AddRange(_skills.Select(skill => GuardianGiftCatalog.SkillToken(skill.SkillId, skill.Level)));
        for (var slot = 0; slot < _runes.Length; slot++)
        {
            var picked = _runes[slot].SelectedIndex;
            if (picked < 1 || picked >= _runeIds[slot].Count) continue;
            arguments.Add(GuardianGiftCatalog.RuneToken(slot, _runeIds[slot][picked] ?? GuardianGiftRules.NoRune));
        }

        return arguments;
    }

    public IReadOnlyList<string> RemoveArguments(GmChecks checks)
    {
        var who = checks.Text(_who, Loc.T(Str.GmAdminPagesTheCharacterName));
        var slot = checks.Number(_slot, Loc.T(Str.GmGuardianSlot), 1, byte.MaxValue);
        return checks.Ok ? [who, slot] : [];
    }

    private void Done(GmOutcome outcome) =>
        _status.Text = string.Join(" ", outcome.Results);

    private void ShowSkills()
    {
        _skillList.ItemsSource = _skills
            .Select(skill => Loc.F(Str.GmGuardianSkillChosen, _catalog.CardOf(skill.SkillId)?.Name ?? string.Empty, skill.SkillId, skill.Level))
            .ToList();
    }

    private void RefreshRunes()
    {
        var type = _guardian.SelectedIndex >= 0 && _guardian.SelectedIndex < _kinds.Count ? _kinds[_guardian.SelectedIndex].Type : 0;
        for (var slot = 0; slot < _runes.Length; slot++)
        {
            var ids = new List<int?> { null, GuardianGiftRules.NoRune };
            var texts = new List<string>
            {
                _catalog.DefaultRuneOf(type, slot) is { } own
                    ? Loc.F(Str.GmGuardianDefaultRune, RuneName(own.SkillId, own.Name))
                    : Loc.T(Str.GmGuardianNoRuneByDefault),
                Loc.T(Str.GmGuardianEmptySlot),
            };
            foreach (var rune in _catalog.RunesForSlot(type, slot))
            {
                ids.Add(rune.SkillId);
                texts.Add(Loc.F(Str.GmGuardianRuneRow, RuneName(rune.SkillId, rune.Name), rune.SkillId));
            }

            _runeIds[slot] = ids;
            _runes[slot].ItemsSource = texts;
            _runes[slot].SelectedIndex = 0;
        }
    }

    private static string RuneName(int skillId, string name) => name.Length > 0 ? name : skillId.ToString(CultureInfo.InvariantCulture);

    private static string GroupName(byte group) => group < GroupNames.Length ? Loc.T(GroupNames[group]) : string.Empty;
}
