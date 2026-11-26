#if UNITY_EDITOR
using UnityEngine;

// Deliberately side-effect-free ability used by the typed Editor regression fixture.
public sealed class RunBuffTestAbility : ActiveAbility
{
    public override bool Activate(ParentShip ship) => true;
}
#endif
