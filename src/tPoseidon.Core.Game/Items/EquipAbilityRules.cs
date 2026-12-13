using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Items;

public sealed class EquipAbilities
{
    public const int AddOperator = 1;
    public const int SubtractOperator = -2;

    private readonly Dictionary<int, (int Operator, float Value)> _entries = new();

    public static EquipAbilities None { get; } = new();

    internal void Add(int ability, int op, float value)
    {
        var held = _entries.TryGetValue(ability, out var current) ? current.Value : 0f;
        _entries[ability] = (op, Combine(op, held, value));
    }

    internal bool TryGet(int ability, out (int Operator, float Value) entry) => _entries.TryGetValue(ability, out entry);

    internal static float Combine(int op, float held, float value) => op switch
    {
        SubtractOperator => held - value,
        AddOperator => held + value,
        _ => held,
    };
}

public sealed class EquipAbilityRules
{
    public const int FirstPropertyId = 24000;
    public const int LastPropertyId = 24003;
    public const int CriticalAbility = 1;

    private readonly Dictionary<int, EquipSpecialAbilityEntry> _set;
    private readonly Dictionary<int, float> _limits;

    public EquipAbilityRules(IEnumerable<EquipSpecialAbilityEntry> set, IEnumerable<EquipAbilityLimitEntry> limits)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(limits);
        var byProperty = new Dictionary<int, EquipSpecialAbilityEntry>();
        foreach (var entry in set) byProperty.TryAdd(entry.PropertyId, entry);
        var byAbility = new Dictionary<int, float>();
        foreach (var entry in limits) byAbility.TryAdd(entry.Ability, entry.Limit);
        _set = byProperty;
        _limits = byAbility;
    }

    public static EquipAbilityRules Empty { get; } = new(Array.Empty<EquipSpecialAbilityEntry>(), Array.Empty<EquipAbilityLimitEntry>());

    public static bool IsAbilityProperty(int propertyId) => propertyId is >= FirstPropertyId and <= LastPropertyId;

    public EquipAbilities Totals(IEnumerable<IReadOnlyList<ItemProperty>> wornProperties)
    {
        ArgumentNullException.ThrowIfNull(wornProperties);
        var totals = new EquipAbilities();
        foreach (var properties in wornProperties)
        {
            for (var slot = 0; slot <= ItemPropertyTypes.LastMixSlot; slot++)
            {
                foreach (var found in properties.Where(property => property.Type == slot).Take(1))
                {
                    var propertyId = (ushort)found.Id;
                    if (!IsAbilityProperty(propertyId) || !_set.TryGetValue(propertyId, out var row)) continue;
                    totals.Add(row.Ability, row.Operator, found.Value);
                }
            }
        }
        return totals;
    }

    public int Adjust(EquipAbilities totals, int ability, int baseValue)
    {
        ArgumentNullException.ThrowIfNull(totals);
        if (!totals.TryGet(ability, out var entry)) return baseValue;
        var limit = _limits.TryGetValue(ability, out var held) ? held : 0f;
        var value = limit < entry.Value ? limit : entry.Value;
        return entry.Operator switch
        {
            EquipAbilities.AddOperator => (int)((float)baseValue + value),
            EquipAbilities.SubtractOperator => (int)((float)baseValue - value),
            _ => baseValue,
        };
    }
}
