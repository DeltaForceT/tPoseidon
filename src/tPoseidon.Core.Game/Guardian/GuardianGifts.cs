using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Guardian;

public sealed record GuardianGiftKind(int Type, string Name, byte FType, IReadOnlyList<int> RuneColours, IReadOnlyList<int> DefaultRunes);

public sealed record GuardianGiftGrade(byte RareType, string Title);

public sealed record GuardianGiftCard(int SkillId, string Name, byte Group, int RequiredAbility, IReadOnlyList<SkillRequirement> PreSkills);

public sealed record GuardianGiftRune(int SkillId, string Name, int Colour, int Ability, short Level);

public sealed record GuardianGiftSkill(int SkillId, short Level);

public sealed record GuardianGiftRuneSlot(int Slot, int SkillId);

public sealed record GuardianGiftRequest(int GuardianType, byte RareType, int SkillPoint, IReadOnlyList<GuardianGiftSkill> Skills, IReadOnlyList<GuardianGiftRuneSlot> Runes);

public sealed record GuardianGiftDraft(
    string Name,
    short GuardianType,
    byte FType,
    byte RareType,
    byte PtsP,
    byte PtsM,
    byte PtsS,
    byte PtsC,
    int SkillPoint,
    IReadOnlyList<GuardianSkill> Skills)
{
    public GuardianGift ToGift(ulong characterId, int summonSkillId) =>
        new(characterId, Name, GuardianType, FType, RareType, PtsP, PtsM, PtsS, PtsC, SkillPoint, summonSkillId, Skills);
}

public sealed record GuardianGiftPlan(GuardianGiftError Error, GuardianGiftDraft? Draft)
{
    public bool Succeeded => Error == GuardianGiftError.None;

    public static GuardianGiftPlan Refused(GuardianGiftError error) => new(error, null);
}

public static class GuardianGiftRules
{
    public const byte PlainGrade = 0;
    public const string PlainWord = "plain";
    public const int SkillPointMax = byte.MaxValue;
    public const int RuneSlotCount = GuardianRuneRules.AbilityScanSlots;
    public const int ColouredRuneSlots = GuardianTables.RuneSlotCount;
    public const int SkillLimit = GuardianCardRules.GroupSize;
    public const int NoRune = 0;

    private static readonly (int First, int Last, int Ability)[] AbilityRanges =
    [
        (1100, 1100 + 0x6F, 1),
        (2100, 2100 + 0x7A, 2),
        (3100, 3100 + 0x6F, 4),
        (4100, 4100 + 0x6F, 8),
    ];

    private static readonly Dictionary<byte, byte> EmpathyByGrade = new()
    {
        [PlainGrade] = 1,
        [4] = 2,
        [3] = 3,
        [2] = 4,
        [1] = 5,
    };

    public static int RequiredAbility(int skillId, byte group)
    {
        if (group >= AbilityRanges.Length) return 0;
        var (first, last, ability) = AbilityRanges[group];
        return skillId >= first && skillId <= last ? ability : 0;
    }

    public static byte Empathy(byte rareType) => EmpathyByGrade.GetValueOrDefault(rareType, (byte)1);
}

public sealed class GuardianGiftCatalog
{
    private readonly GuardianTables _tables;
    private readonly IReadOnlyDictionary<int, string> _names;
    private readonly Dictionary<int, GuardianGiftKind> _kinds;
    private readonly Dictionary<byte, GuardianGiftGrade> _grades;
    private readonly Dictionary<int, GuardianGiftCard> _cards;
    private readonly Dictionary<int, GuardianGiftRune> _runes;
    private readonly IReadOnlyDictionary<int, string> _runeNames;

    public GuardianGiftCatalog(
        GuardianTables tables,
        IReadOnlyDictionary<int, string> guardianNames,
        IReadOnlyList<GuardianRareTitleEntry> rareTitles,
        IReadOnlyList<SkillCardEntry> skillCards,
        IReadOnlyDictionary<int, string> runeNames)
    {
        _tables = tables ?? throw new ArgumentNullException(nameof(tables));
        _names = guardianNames ?? throw new ArgumentNullException(nameof(guardianNames));
        ArgumentNullException.ThrowIfNull(rareTitles);
        ArgumentNullException.ThrowIfNull(skillCards);
        ArgumentNullException.ThrowIfNull(runeNames);
        _runeNames = runeNames;
        _kinds = tables.Params.Values
            .Where(param => guardianNames.ContainsKey(param.Id))
            .OrderBy(param => param.Id)
            .ToDictionary(param => param.Id, param => new GuardianGiftKind(param.Id, guardianNames[param.Id], (byte)param.FType, param.RuneStones, param.DefaultRuneSkills));
        _grades = rareTitles
            .Where(title => title.RareType is > 0 and <= byte.MaxValue)
            .GroupBy(title => (byte)title.RareType)
            .ToDictionary(group => group.Key, group => new GuardianGiftGrade(group.Key, group.First().Title));
        _cards = new Dictionary<int, GuardianGiftCard>();
        foreach (var card in skillCards.Where(card => (card.Options & 1) != 0 && GuardianCardRules.GroupOf(card.CardType) != GuardianCardRules.NoGroup))
        {
            var group = GuardianCardRules.GroupOf(card.CardType);
            _cards.TryAdd(card.AffectionSkill, new GuardianGiftCard(
                card.AffectionSkill, card.Name, group, GuardianGiftRules.RequiredAbility(card.AffectionSkill, group),
                card.PreSkills.Where(pre => pre.SkillId != 0).ToArray()));
        }
        _runes = new Dictionary<int, GuardianGiftRune>();
        foreach (var rune in tables.RuneSkills.Values.OrderBy(row => row.ItemId))
        {
            _runes.TryAdd(rune.RuneSkillId, new GuardianGiftRune(
                rune.RuneSkillId, runeNames.GetValueOrDefault(rune.RuneSkillId, string.Empty), rune.RuneStoneType, rune.RuneAbility, (short)rune.Level));
        }
    }

    public IReadOnlyList<GuardianGiftKind> Kinds => _kinds.Values.ToArray();

    public IReadOnlyList<GuardianGiftGrade> Grades => _grades.Values.OrderBy(grade => grade.RareType).ToArray();

    public IReadOnlyList<GuardianGiftCard> Cards => _cards.Values.OrderBy(card => card.Group).ThenBy(card => card.SkillId).ToArray();

    public IReadOnlyList<GuardianGiftRune> Runes => _runes.Values.OrderBy(rune => rune.SkillId).ToArray();

    public GuardianGiftKind? KindOf(int type) => _kinds.GetValueOrDefault(type);

    public GuardianGiftGrade? GradeOf(byte rareType) => _grades.GetValueOrDefault(rareType);

    public GuardianGiftCard? CardOf(int skillId) => _cards.GetValueOrDefault(skillId);

    public GuardianGiftRune? RuneOf(int skillId) => _runes.GetValueOrDefault(skillId);

    public IReadOnlyList<GuardianGiftRune> RunesForSlot(int guardianType, int slot)
    {
        if (!_kinds.TryGetValue(guardianType, out var kind) || slot < 0 || slot >= GuardianGiftRules.RuneSlotCount) return [];
        if (slot >= GuardianGiftRules.ColouredRuneSlots || slot >= kind.RuneColours.Count) return Runes;
        var colour = kind.RuneColours[slot];
        return Runes.Where(rune => rune.Colour == colour).ToArray();
    }

    public GuardianGiftRune? DefaultRuneOf(int guardianType, int slot) =>
        _kinds.TryGetValue(guardianType, out var kind) && slot >= 0 && slot < kind.DefaultRunes.Count && slot < kind.RuneColours.Count && kind.DefaultRunes[slot] != 0
            ? new GuardianGiftRune(kind.DefaultRunes[slot], _runeNames.GetValueOrDefault(kind.DefaultRunes[slot], string.Empty), kind.RuneColours[slot], 0, GuardianRuneRules.DefaultLevel)
            : null;

    public const string SkillPrefix = "skill=";
    public const string RunePrefix = "rune=";
    public const char PairSeparator = ':';
    public const string EmptyRune = "none";

    public GuardianGiftError TryParse(string guardian, string grade, string points, IReadOnlyList<string> tokens, out GuardianGiftRequest request)
    {
        ArgumentNullException.ThrowIfNull(guardian);
        ArgumentNullException.ThrowIfNull(grade);
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(tokens);
        request = new GuardianGiftRequest(0, 0, 0, [], []);
        var type = KindByText(guardian);
        if (type is null) return GuardianGiftError.UnknownGuardian;
        var rare = GradeByText(grade);
        if (rare is null) return GuardianGiftError.UnknownGrade;
        if (!int.TryParse(points.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var skillPoint)) return GuardianGiftError.SkillPointRange;
        var skills = new List<GuardianGiftSkill>();
        var runes = new List<GuardianGiftRuneSlot>();
        foreach (var raw in tokens)
        {
            var token = raw.Trim();
            var split = token.LastIndexOf(PairSeparator);
            if (split < 0) return GuardianGiftError.BadArguments;
            var left = token[..split];
            var right = token[(split + 1)..].Trim();
            if (token.StartsWith(SkillPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var idText = left[SkillPrefix.Length..].Trim();
                var skillId = SkillByText(idText);
                if (skillId is null) return GuardianGiftError.UnknownSkill;
                if (!short.TryParse(right, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var level)) return GuardianGiftError.SkillLevel;
                skills.Add(new GuardianGiftSkill(skillId.Value, level));
            }
            else if (token.StartsWith(RunePrefix, StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(left[RunePrefix.Length..].Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var humanSlot)) return GuardianGiftError.RuneSlot;
                var runeId = right.Equals(EmptyRune, StringComparison.OrdinalIgnoreCase) ? GuardianGiftRules.NoRune : RuneByText(right);
                if (runeId is null) return GuardianGiftError.UnknownRune;
                runes.Add(new GuardianGiftRuneSlot(humanSlot - 1, runeId.Value));
            }
            else
            {
                return GuardianGiftError.BadArguments;
            }
        }
        request = new GuardianGiftRequest(type.Value, rare.Value, skillPoint, skills, runes);
        return GuardianGiftError.None;
    }

    public static string SkillToken(int skillId, int level) => $"{SkillPrefix}{skillId}{PairSeparator}{level}";

    public static string RuneToken(int slot, int runeSkillId) => $"{RunePrefix}{slot + 1}{PairSeparator}{(runeSkillId == GuardianGiftRules.NoRune ? EmptyRune : runeSkillId.ToString(System.Globalization.CultureInfo.InvariantCulture))}";

    private int? KindByText(string text)
    {
        text = text.Trim();
        if (int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)) return _kinds.ContainsKey(id) ? id : null;
        return _kinds.Values.Where(kind => kind.Name.Equals(text, StringComparison.OrdinalIgnoreCase)).Select(kind => (int?)kind.Type).FirstOrDefault();
    }

    private byte? GradeByText(string text)
    {
        text = text.Trim();
        if (byte.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var rare)) return rare == GuardianGiftRules.PlainGrade || _grades.ContainsKey(rare) ? rare : null;
        if (text.Equals(GuardianGiftRules.PlainWord, StringComparison.OrdinalIgnoreCase)) return GuardianGiftRules.PlainGrade;
        return _grades.Values
            .Where(grade => grade.Title.Equals(text, StringComparison.OrdinalIgnoreCase) || grade.Title.EndsWith(" " + text, StringComparison.OrdinalIgnoreCase))
            .Select(grade => (byte?)grade.RareType)
            .FirstOrDefault();
    }

    private int? SkillByText(string text)
    {
        if (int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)) return id;
        return _cards.Values.Where(card => card.Name.Equals(text, StringComparison.OrdinalIgnoreCase)).Select(card => (int?)card.SkillId).FirstOrDefault();
    }

    private int? RuneByText(string text)
    {
        if (int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)) return id;
        return _runeNames.Where(pair => pair.Value.Equals(text, StringComparison.OrdinalIgnoreCase)).Select(pair => (int?)pair.Key).FirstOrDefault();
    }

    public GuardianGiftPlan Plan(GuardianGiftRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_kinds.TryGetValue(request.GuardianType, out var kind)) return GuardianGiftPlan.Refused(GuardianGiftError.UnknownGuardian);
        if (request.RareType != GuardianGiftRules.PlainGrade && !_grades.ContainsKey(request.RareType)) return GuardianGiftPlan.Refused(GuardianGiftError.UnknownGrade);
        if (request.SkillPoint < 0 || request.SkillPoint > GuardianGiftRules.SkillPointMax) return GuardianGiftPlan.Refused(GuardianGiftError.SkillPointRange);
        var runes = PlanRunes(kind, request.Runes, out var runeError);
        if (runeError != GuardianGiftError.None) return GuardianGiftPlan.Refused(runeError);
        var cards = PlanCards(request.Skills, runes, out var cardError);
        if (cardError != GuardianGiftError.None) return GuardianGiftPlan.Refused(cardError);
        var empathy = GuardianGiftRules.Empathy(request.RareType);
        var draft = new GuardianGiftDraft(
            kind.Name, (short)kind.Type, kind.FType, request.RareType, empathy, empathy, empathy, empathy, request.SkillPoint,
            cards.Concat(runes.Select(pair => pair.Skill)).ToArray());
        return new GuardianGiftPlan(GuardianGiftError.None, draft);
    }

    private List<(GuardianSkill Skill, int Ability)> PlanRunes(GuardianGiftKind kind, IReadOnlyList<GuardianGiftRuneSlot> chosen, out GuardianGiftError error)
    {
        error = GuardianGiftError.None;
        var placed = new Dictionary<int, GuardianGiftRuneSlot>();
        foreach (var choice in chosen)
        {
            if (choice.Slot < 0 || choice.Slot >= GuardianGiftRules.RuneSlotCount || !placed.TryAdd(choice.Slot, choice))
            {
                error = GuardianGiftError.RuneSlot;
                return [];
            }
        }
        var result = new List<(GuardianSkill, int)>();
        for (var slot = 0; slot < GuardianGiftRules.RuneSlotCount; slot++)
        {
            if (!placed.TryGetValue(slot, out var choice))
            {
                if (DefaultRuneOf(kind.Type, slot) is { } fallback)
                {
                    result.Add((new GuardianSkill(fallback.SkillId, GuardianSkillType.Special, GuardianRuneRules.TypeOf(fallback.SkillId), fallback.Level, (byte)slot), AbilityOf(fallback.SkillId)));
                }
                continue;
            }
            if (choice.SkillId == GuardianGiftRules.NoRune) continue;
            var fits = DefaultRuneOf(kind.Type, slot) is { } own && own.SkillId == choice.SkillId
                ? own
                : RunesForSlot(kind.Type, slot).FirstOrDefault(rune => rune.SkillId == choice.SkillId);
            if (fits is null)
            {
                error = _runes.ContainsKey(choice.SkillId) ? GuardianGiftError.RuneColour : GuardianGiftError.UnknownRune;
                return [];
            }
            result.Add((new GuardianSkill(fits.SkillId, GuardianSkillType.Special, GuardianRuneRules.TypeOf(fits.SkillId), fits.Level, (byte)slot), AbilityOf(fits.SkillId)));
        }
        return result;
    }

    private int AbilityOf(int runeSkillId) => _tables.RuneSkills.Values.Where(rune => rune.RuneSkillId == runeSkillId).Select(rune => rune.RuneAbility).FirstOrDefault();

    private List<GuardianSkill> PlanCards(IReadOnlyList<GuardianGiftSkill> chosen, List<(GuardianSkill Skill, int Ability)> runes, out GuardianGiftError error)
    {
        error = GuardianGiftError.None;
        if (chosen.Count > GuardianGiftRules.SkillLimit)
        {
            error = GuardianGiftError.TooManySkills;
            return [];
        }
        var abilities = runes.Aggregate(0, (mask, pair) => mask | pair.Ability);
        var levels = new Dictionary<int, int>();
        foreach (var skill in chosen)
        {
            if (!_cards.ContainsKey(skill.SkillId))
            {
                error = GuardianGiftError.UnknownSkill;
                return [];
            }
            if (skill.Level < 1 || skill.Level > GuardianCardRules.MaxLevel)
            {
                error = GuardianGiftError.SkillLevel;
                return [];
            }
            if (!levels.TryAdd(skill.SkillId, skill.Level))
            {
                error = GuardianGiftError.SkillRepeated;
                return [];
            }
        }
        var cards = new List<GuardianSkill>();
        foreach (var skill in chosen)
        {
            var card = _cards[skill.SkillId];
            if (card.RequiredAbility != 0 && (abilities & card.RequiredAbility) == 0)
            {
                error = GuardianGiftError.SkillNeedsRune;
                return [];
            }
            if (card.PreSkills.Any(pre => levels.GetValueOrDefault(pre.SkillId) < pre.Level))
            {
                error = GuardianGiftError.SkillNeedsPreSkill;
                return [];
            }
            cards.Add(new GuardianSkill(skill.SkillId, GuardianSkillType.Card, card.Group, skill.Level, (byte)cards.Count));
        }
        return cards;
    }
}
