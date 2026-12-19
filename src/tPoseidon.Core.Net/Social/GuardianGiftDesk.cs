using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Guardian;

namespace tPoseidon.Core.Net.Social;

public sealed record GuardianGiftOutcome(GuardianGiftError Error, ulong CharacterId, GuardianGiftResult? Result)
{
    public bool Succeeded => Error == GuardianGiftError.None;
}

public sealed record GuardianRemoveOutcome(GuardianGiftError Error, ulong CharacterId, GuardianRemoval? Removal)
{
    public bool Succeeded => Error == GuardianGiftError.None;
}

public sealed class GuardianGiftDesk
{
    public const int NameIndex = 0;
    public const int GuardianIndex = 1;
    public const int GradeIndex = 2;
    public const int PointsIndex = 3;
    public const int FixedArguments = 4;
    public const int RemoveArguments = 2;
    public const int RemoveSlotIndex = 1;

    private readonly GuardianGiftCatalog _catalog;
    private readonly Func<string, ulong?> _character;
    private readonly Func<GuardianGift, GuardianGiftResult> _give;
    private readonly Func<ulong, byte, GuardianRemoval> _remove;
    private readonly int _summonSkillId;

    public GuardianGiftDesk(GuardianGiftCatalog catalog, Func<string, ulong?> character, Func<GuardianGift, GuardianGiftResult> give, Func<ulong, byte, GuardianRemoval> remove, int summonSkillId)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _character = character ?? throw new ArgumentNullException(nameof(character));
        _give = give ?? throw new ArgumentNullException(nameof(give));
        _remove = remove ?? throw new ArgumentNullException(nameof(remove));
        _summonSkillId = summonSkillId;
    }

    public GuardianGiftOutcome Give(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count < FixedArguments) return new GuardianGiftOutcome(GuardianGiftError.BadArguments, 0, null);
        var parsed = _catalog.TryParse(arguments[GuardianIndex], arguments[GradeIndex], arguments[PointsIndex], arguments.Skip(FixedArguments).ToArray(), out var request);
        if (parsed != GuardianGiftError.None) return new GuardianGiftOutcome(parsed, 0, null);
        var plan = _catalog.Plan(request);
        if (plan.Draft is not { } draft) return new GuardianGiftOutcome(plan.Error, 0, null);
        if (_character(arguments[NameIndex]) is not { } characterId) return new GuardianGiftOutcome(GuardianGiftError.NoCharacter, 0, null);
        var result = _give(draft.ToGift(characterId, _summonSkillId));
        return new GuardianGiftOutcome(result.Error, characterId, result);
    }

    public int SummonSkillId => _summonSkillId;

    public GuardianRemoveOutcome Remove(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count != RemoveArguments
            || !byte.TryParse(arguments[RemoveSlotIndex], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
            || number == 0)
        {
            return new GuardianRemoveOutcome(GuardianGiftError.BadArguments, 0, null);
        }
        if (_character(arguments[NameIndex]) is not { } characterId) return new GuardianRemoveOutcome(GuardianGiftError.NoCharacter, 0, null);
        var removal = _remove(characterId, (byte)(number - 1));
        return new GuardianRemoveOutcome(removal.Error, characterId, removal);
    }
}
