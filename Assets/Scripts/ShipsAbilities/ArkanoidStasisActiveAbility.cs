using UnityEngine;

public sealed class ArkanoidStasisActiveAbility : ActiveAbility
{
    public override bool DealsActiveAbilityDamage => true;
    [SerializeField] private ArkanoidPassiveAbility arkanoidPassiveAbility;
    protected override bool HasBlockingActiveEffect => arkanoidPassiveAbility != null && arkanoidPassiveAbility.IsStasisActive;

    public override bool Activate(ParentShip owner)
    {
        if (arkanoidPassiveAbility == null && owner != null)
            arkanoidPassiveAbility = owner.GetComponent<ArkanoidPassiveAbility>();
        if (arkanoidPassiveAbility == null)
            arkanoidPassiveAbility = GetComponent<ArkanoidPassiveAbility>();

        return arkanoidPassiveAbility != null
            && arkanoidPassiveAbility.TryActivateStasis();
    }
}
