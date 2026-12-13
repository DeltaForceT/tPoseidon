using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Items;

public readonly record struct EquipSkillGrant(int SkillId, int Level);

public readonly record struct WornProperties(bool IsWeapon, IReadOnlyList<ItemProperty> Properties);

public sealed record WornPropertySkills(IReadOnlyDictionary<int, int> Protections, EquipSkillGrant? Grant)
{
    public static WornPropertySkills None { get; } = new(new Dictionary<int, int>(), null);
}

public sealed class EquipPropertySkillRules
{
    public const int FirstProtectionPropertyId = 23000;
    public const int LastProtectionPropertyId = 23011;
    public const int FirstGrantPropertyId = 25000;
    public const int LastGrantPropertyId = 25006;

    private readonly Dictionary<int, IReadOnlyList<int>> _protections;
    private readonly Dictionary<int, int> _grants;

    public EquipPropertySkillRules(IEnumerable<ProtectionSetEntry> protections, IEnumerable<ItemPropToSkillEntry> grants)
    {
        ArgumentNullException.ThrowIfNull(protections);
        ArgumentNullException.ThrowIfNull(grants);
        var byProperty = new Dictionary<int, IReadOnlyList<int>>();
        foreach (var entry in protections) byProperty.TryAdd(entry.PropertyId, entry.Skills);
        var bySkill = new Dictionary<int, int>();
        foreach (var entry in grants) bySkill.TryAdd(entry.PropertyId, entry.SkillId);
        _protections = byProperty;
        _grants = bySkill;
    }

    public static EquipPropertySkillRules Empty { get; } = new(Array.Empty<ProtectionSetEntry>(), Array.Empty<ItemPropToSkillEntry>());

    public static bool IsProtectionProperty(int propertyId) => propertyId is >= FirstProtectionPropertyId and <= LastProtectionPropertyId;

    public static bool IsGrantProperty(int propertyId) => propertyId is >= FirstGrantPropertyId and <= LastGrantPropertyId;

    public WornPropertySkills Resolve(IReadOnlyList<WornProperties> worn, Func<int, bool> skillExists)
    {
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(skillExists);
        var protections = Protections(worn.Select(held => held.Properties));
        var weapon = worn.FirstOrDefault(held => held.IsWeapon);
        var grant = weapon.Properties is null ? null : WeaponGrant(weapon.Properties);
        return new WornPropertySkills(protections, grant is { } found && skillExists(found.SkillId) ? grant : null);
    }

    public IReadOnlyDictionary<int, int> Protections(IEnumerable<IReadOnlyList<ItemProperty>> wornProperties)
    {
        ArgumentNullException.ThrowIfNull(wornProperties);
        var totals = new Dictionary<int, int>();
        foreach (var properties in wornProperties)
        {
            for (var slot = 0; slot <= ItemPropertyTypes.LastMixSlot; slot++)
            {
                foreach (var found in properties.Where(property => property.Type == slot).Take(1))
                {
                    var propertyId = (ushort)found.Id;
                    if (!IsProtectionProperty(propertyId) || !_protections.TryGetValue(propertyId, out var skills)) continue;
                    foreach (var skill in skills) totals[skill] = totals.GetValueOrDefault(skill) + found.Value;
                }
            }
        }
        foreach (var skill in totals.Where(total => total.Value < 1).Select(total => total.Key).ToArray()) totals.Remove(skill);
        return totals;
    }

    public EquipSkillGrant? WeaponGrant(IReadOnlyList<ItemProperty> weaponProperties)
    {
        ArgumentNullException.ThrowIfNull(weaponProperties);
        for (var slot = 0; slot <= ItemPropertyTypes.LastMixSlot; slot++)
        {
            foreach (var found in weaponProperties.Where(property => property.Type == slot).Take(1))
            {
                var propertyId = (ushort)found.Id;
                if (!IsGrantProperty(propertyId)) continue;
                return _grants.TryGetValue(propertyId, out var skillId) ? new EquipSkillGrant(skillId, found.Value) : null;
            }
        }
        return null;
    }
}
