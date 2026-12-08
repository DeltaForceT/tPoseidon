namespace tPoseidon.Core.Game.Guardian;

public sealed class GuardianAutoDefense
{
    public ushort Target { get; private set; }

    public bool Engaged => Target != 0;

    public bool Engage(ushort attackerEntityId, bool ownerHasTarget, bool guardianCasting)
    {
        if (attackerEntityId == 0 || ownerHasTarget || guardianCasting || Engaged) return false;
        Target = attackerEntityId;
        return true;
    }

    public void Release() => Target = 0;
}
