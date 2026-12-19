using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Game.Progression;

namespace tPoseidon.Core.InterServer;

public sealed class PlayerProfiler
{
    private readonly IItemStore _items;
    private readonly ISkillStore _skills;
    private readonly ICharStore _characters;
    private readonly IGuardianStateStore? _guardians;
    private readonly IGuardianEditStore? _guardianEdits;

    public PlayerProfiler(IItemStore items, ISkillStore skills, ICharStore characters, IGuardianStateStore? guardians, IGuardianEditStore? guardianEdits)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _skills = skills ?? throw new ArgumentNullException(nameof(skills));
        _characters = characters ?? throw new ArgumentNullException(nameof(characters));
        _guardians = guardians;
        _guardianEdits = guardianEdits;
    }

    public ProfileResult Run(ulong characterId, ProfileRequest request)
    {
        if (_characters.GetCharacterById(characterId) is not { } character) return ProfileResult.Refused(ProfileError.NoCharacter);
        return request.Op switch
        {
            ProfileOp.LearnSkill => Learn(character, request),
            ProfileOp.ForgetSkill => Forget(character, request),
            ProfileOp.Unequip => Unequip(character, request, delete: false),
            ProfileOp.DeleteWorn => Unequip(character, request, delete: true),
            ProfileOp.Equip => Equip(character, request),
            ProfileOp.GiveWorn => GiveWorn(character, request),
            ProfileOp.TakeCard => TakeCard(character, request),
            ProfileOp.SortCards => SortCards(character, request),
            ProfileOp.GuardianLevel or ProfileOp.GuardianPoints or ProfileOp.GuardianRune or ProfileOp.GuardianSkill => Guardian(character, request),
            ProfileOp.LowerLevel => LowerLevel(character, request),
            ProfileOp.LowerTmLevel => LowerTmLevel(character, request),
            _ => ProfileResult.Refused(ProfileError.BadArguments),
        };
    }

    private ProfileResult LowerLevel(Character character, ProfileRequest request)
    {
        if (request.Value < LevelExpChart.FirstLevel || request.Value > ushort.MaxValue) return ProfileResult.Refused(ProfileError.BadLevel);
        var lowered = LevelLowering.Level(character.Level, StatusValueChart.PointsOf(character), character.AttrPoints, LevelLowering.WeightsOf(character), request.Value);
        if (lowered is null) return ProfileResult.Refused(ProfileError.NotLower);
        var snapshot = LevelLowering.Snapshot(character, lowered.Level, 0, lowered.StatPoints, lowered.BonusPoints, character.TmLevel, character.TmExp, character.TmPoint);
        return _characters.SaveCharacterStats(character.CharacterId, snapshot) ? ProfileResult.Done(lowered.Level) : ProfileResult.Refused(ProfileError.StoreFailed);
    }

    private ProfileResult LowerTmLevel(Character character, ProfileRequest request)
    {
        if (request.Value < TmLevelChart.FirstLevel || request.Value > TmLevelChart.LastLevel) return ProfileResult.Refused(ProfileError.BadLevel);
        var lowered = LevelLowering.TmLevel(character.TmLevel, character.TmPoint, request.Value);
        if (lowered is null) return ProfileResult.Refused(ProfileError.NotLower);
        var snapshot = LevelLowering.Snapshot(character, character.Level, character.Exp, StatusValueChart.PointsOf(character), character.AttrPoints, lowered.Value.TmLevel, 0, lowered.Value.TmPoint);
        return _characters.SaveCharacterStats(character.CharacterId, snapshot) ? ProfileResult.Done(lowered.Value.TmLevel) : ProfileResult.Refused(ProfileError.StoreFailed);
    }

    private ProfileResult Learn(Character character, ProfileRequest request)
    {
        if (request.Id <= 0 || request.Value < 1 || request.Value > ProfileRules.SkillHighestLevel) return ProfileResult.Refused(ProfileError.BadLevel);
        var held = _skills.Find(character.CharacterId, request.Id);
        if (held is not null && held.SkillLevel >= request.Value) return ProfileResult.Refused(ProfileError.NotHigher);
        _skills.Upsert(new Skill { CharacterId = character.CharacterId, SkillId = request.Id, SkillLevel = request.Value });
        return ProfileResult.Done(request.Value);
    }

    private ProfileResult Forget(Character character, ProfileRequest request) =>
        _skills.Delete(character.CharacterId, request.Id) ? ProfileResult.Done() : ProfileResult.Refused(ProfileError.NoSkill);

    private ProfileResult Unequip(Character character, ProfileRequest request, bool delete)
    {
        var worn = Worn(character.CharacterId).FirstOrDefault(item => item.ItemUid == request.Uid);
        if (worn is null) return ProfileResult.Refused(ProfileError.NoItem);
        if (delete) return _items.Delete(worn.ItemUid) ? ProfileResult.Done(worn.SlotPosition) : ProfileResult.Refused(ProfileError.StoreFailed);
        var bag = Bag(character.CharacterId);
        if (_items.BagSlotsInUse(character.CharacterId) - 1 >= PickupRules.BagCapacity && bag.Count >= PickupRules.BagCapacity) return ProfileResult.Refused(ProfileError.NoRoom);
        return _items.MoveToSlot(worn.ItemUid, SlotKind.Inventory, EquipmentRules.FirstFreeBagPosition(bag))
            ? ProfileResult.Done(worn.SlotPosition)
            : ProfileResult.Refused(ProfileError.StoreFailed);
    }

    private ProfileResult Equip(Character character, ProfileRequest request)
    {
        if (request.Value < 0 || request.Value >= EquipmentSlot.Count) return ProfileResult.Refused(ProfileError.BadSlot);
        var item = Bag(character.CharacterId).FirstOrDefault(held => held.ItemUid == request.Uid);
        if (item is null || (request.Id != 0 && item.ItemIndex != request.Id)) return ProfileResult.Refused(ProfileError.NoItem);
        var slot = (byte)request.Value;
        var occupant = Worn(character.CharacterId).FirstOrDefault(held => held.SlotPosition == slot);
        var freed = item.SlotPosition;
        if (occupant is not null && !_items.MoveToSlot(occupant.ItemUid, SlotKind.Inventory, freed)) return ProfileResult.Refused(ProfileError.StoreFailed);
        if (_items.MoveToSlot(item.ItemUid, SlotKind.Equipment, slot)) return ProfileResult.Done(slot);
        if (occupant is not null) _items.MoveToSlot(occupant.ItemUid, SlotKind.Equipment, slot);
        return ProfileResult.Refused(ProfileError.StoreFailed);
    }

    private ProfileResult GiveWorn(Character character, ProfileRequest request)
    {
        if (request.Id <= 0) return ProfileResult.Refused(ProfileError.NoItem);
        if (request.Value < 0 || request.Value >= EquipmentSlot.Count) return ProfileResult.Refused(ProfileError.BadSlot);
        var slot = (byte)request.Value;
        var occupant = Worn(character.CharacterId).FirstOrDefault(held => held.SlotPosition == slot);
        if (occupant is not null)
        {
            var bag = Bag(character.CharacterId);
            if (bag.Count >= PickupRules.BagCapacity) return ProfileResult.Refused(ProfileError.NoRoom);
            if (!_items.MoveToSlot(occupant.ItemUid, SlotKind.Inventory, EquipmentRules.FirstFreeBagPosition(bag))) return ProfileResult.Refused(ProfileError.StoreFailed);
        }

        var made = _items.GrantToCharacter(character.CharacterId, request.Id, request.ItemClass, SlotKind.Equipment, slot, 1);
        return ProfileResult.Done((long)made.ItemUid, 1);
    }

    private ProfileResult TakeCard(Character character, ProfileRequest request)
    {
        if (request.Count == 0) return ProfileResult.Refused(ProfileError.BadLevel);
        var held = Bag(character.CharacterId).FirstOrDefault(item => item.ItemUid == request.Uid);
        if (held is null || (request.Id != 0 && held.ItemIndex != request.Id)) return ProfileResult.Refused(ProfileError.NoItem);
        if (request.Count > held.Stack) return ProfileResult.Refused(ProfileError.BadLevel);
        if (request.Count == held.Stack)
        {
            return _items.Delete(held.ItemUid) ? ProfileResult.Done(0, request.Count) : ProfileResult.Refused(ProfileError.StoreFailed);
        }

        return ProfileResult.Done(_items.AdjustStack(held.ItemUid, -request.Count), request.Count);
    }

    private ProfileResult SortCards(Character character, ProfileRequest request)
    {
        var uids = request.Uids ?? Array.Empty<ulong>();
        var bag = Bag(character.CharacterId).ToDictionary(item => item.ItemUid);
        if (uids.Count == 0 || uids.Distinct().Count() != uids.Count || uids.Any(uid => !bag.ContainsKey(uid))) return ProfileResult.Refused(ProfileError.NoItem);
        var positions = uids.Select(uid => bag[uid].SlotPosition).OrderBy(position => position).ToList();
        var moved = 0;
        for (var index = 0; index < uids.Count; index++)
        {
            if (bag[uids[index]].SlotPosition == positions[index]) continue;
            if (!_items.MoveToSlot(uids[index], SlotKind.Inventory, positions[index])) return ProfileResult.Refused(ProfileError.StoreFailed);
            moved++;
        }

        return ProfileResult.Done(uids.Count, (ushort)moved);
    }

    private ProfileResult Guardian(Character character, ProfileRequest request)
    {
        if (_guardians is null) return ProfileResult.Refused(ProfileError.NotHere);
        var login = _guardians.LoadLogin(character.CharacterId);
        if (request.Extra < 0 || request.Extra > byte.MaxValue || login.Guardians.FirstOrDefault(summary => summary.SlotNum == request.Extra) is not { } summary) return ProfileResult.Refused(ProfileError.NoGuardian);
        if (_guardians.Load(character.CharacterId, summary.GuardianUid) is not { } state) return ProfileResult.Refused(ProfileError.NoGuardian);
        switch (request.Op)
        {
            case ProfileOp.GuardianLevel:
                if (request.Value < 1 || request.Value > ProfileRules.GuardianHighestLevel) return ProfileResult.Refused(ProfileError.BadLevel);
                return Saved(_guardians.SaveLevelUp(state.GuardianUid, (short)request.Value, state.StatPoints, state.SkillPoint), request.Value);
            case ProfileOp.GuardianPoints:
                if (request.Value < 0 || request.Value > ProfileRules.GuardianPointsMost) return ProfileResult.Refused(ProfileError.BadLevel);
                var cards = state.Skills.Where(skill => skill.Type == GuardianSkillType.Card).ToList();
                return Saved(cards.Count > 0
                    ? _guardians.SaveCards(state.GuardianUid, request.Value, cards.Count, cards)
                    : _guardians.SaveLevelUp(state.GuardianUid, state.Level, state.StatPoints, request.Value), request.Value);
            case ProfileOp.GuardianRune:
                if (_guardianEdits is null) return ProfileResult.Refused(ProfileError.NotHere);
                if (request.Value < 0 || request.Value >= ProfileRules.GuardianRuneSlots) return ProfileResult.Refused(ProfileError.BadSlot);
                return Saved(_guardianEdits.SetRune(state.GuardianUid, (byte)request.Value, request.Id, request.ItemClass, (short)request.Count), request.Id);
            default:
                return GuardianSkillChange(state, request);
        }
    }

    private ProfileResult GuardianSkillChange(GuardianState state, ProfileRequest request)
    {
        if (request.Id <= 0 || request.Value < 0 || request.Value > ProfileRules.GuardianCardLevelMost) return ProfileResult.Refused(ProfileError.BadLevel);
        var cards = state.Skills.Where(skill => skill.Type == GuardianSkillType.Card).OrderBy(skill => skill.Slot).ToList();
        var at = cards.FindIndex(skill => skill.SkillId == request.Id);
        if (request.Value == 0)
        {
            if (at < 0) return ProfileResult.Refused(ProfileError.NoSkill);
            cards.RemoveAt(at);
        }
        else if (at >= 0)
        {
            cards[at] = cards[at] with { Level = (short)request.Value };
        }
        else
        {
            if (cards.Count >= ProfileRules.GuardianCardLimit) return ProfileResult.Refused(ProfileError.TooMany);
            cards.Add(new GuardianSkill(request.Id, GuardianSkillType.Card, request.ItemClass, (short)request.Value, 0));
        }

        var renumbered = cards.Select((skill, index) => skill with { Slot = (byte)index }).ToList();
        return Saved(_guardians!.SaveCards(state.GuardianUid, state.SkillPoint, renumbered.Count, renumbered), request.Value);
    }

    private static ProfileResult Saved(bool saved, long value) => saved ? ProfileResult.Done(value) : ProfileResult.Refused(ProfileError.StoreFailed);

    private List<Item> Bag(ulong characterId) => _items.GetForCharacterBySlotKind(characterId, SlotKind.Inventory).ToList();

    private List<Item> Worn(ulong characterId) => _items.GetForCharacterBySlotKind(characterId, SlotKind.Equipment).ToList();
}
