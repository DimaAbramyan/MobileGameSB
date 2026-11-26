using UnityEngine;

public abstract partial class PassiveAbility : MonoBehaviour
{
    public virtual IStatValueProvider DisplayStatSnapshot => null;
    [SerializeField]
    protected ParentShip owner;
    protected bool isActive; 

    public virtual void Init(ParentShip ship) { }
    public virtual void ApplyShipMetaStats(ShipMetaRuntimeStats stats) { }
    public virtual void ApplyBattleAbilityDamageMultiplier(
        float damageMultiplier) { }
    public virtual void Off()
    {
        isActive = false;
    }
    public virtual void On()
    {
        isActive = true;
    }
}
