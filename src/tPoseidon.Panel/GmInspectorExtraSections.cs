namespace tPoseidon.Panel;

public static class GmInspectorExtraSections
{
    public static IReadOnlyList<GmInspectorSection> For(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        return
        [
            new("skillList", Loc.T(Str.InspTabSkillList), GmProfileSections.Skills),
            new("equipment", Loc.T(Str.InspTabEquipment), GmProfileSections.Equipment),
            new("wearNew", Loc.T(Str.InspTabWearNew), GmProfileSections.WearNew),
            new("cards", Loc.T(Str.InspTabCards), GmProfileSections.Cards),
            new("guardianEdit", Loc.T(Str.InspTabGuardianEdit), GmProfileSections.GuardianEdit),
            new("lower", Loc.T(Str.InspTabLower), GmProfileSections.Lower),
            new("campItems", Loc.T(Str.InspTabCampItems), GmProfileSections.CampItems),
        ];
    }
}
