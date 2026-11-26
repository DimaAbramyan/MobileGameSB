using UnityEngine;

public abstract class TeamTimedBuff : CollectiblePickup
{
    protected virtual PlayerEffectType? TimedEffectType => null;

    protected override bool TryApplyCollection(ParentShip collectorShip)
    {
        PlayerController playerController =
            collectorShip.GetComponentInParent<PlayerController>();
        if (playerController == null)
            return false;

        ApplyToTeam(playerController);
        if (TimedEffectType is PlayerEffectType type)
            playerController.ExtendOtherTimedPickups(type, collectorShip.TimedPickupExtension);
        return true;
    }

    protected abstract void ApplyToTeam(PlayerController playerController);
}
