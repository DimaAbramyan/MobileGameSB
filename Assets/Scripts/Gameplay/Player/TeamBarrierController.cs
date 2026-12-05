using System;
using UnityEngine;

// Compatibility entry point for effects targeting the whole team. Each grant is ship-owned.
[DisallowMultipleComponent]
public sealed class TeamBarrierController : MonoBehaviour
{
    public bool IsActive => CurrentHealth > 0f;
    public float CurrentHealth => GetTemporaryHealth(false);
    public float MaximumHealth => GetTemporaryHealth(true);
    public float HealthNormalized => MaximumHealth > 0f ? Mathf.Clamp01(CurrentHealth / MaximumHealth) : 0f;

    public bool Activate(float health)
    {
        if (!float.IsFinite(health) || health <= 0f) return false;
        bool granted = false;
        for (int i = 0; i < transform.childCount; i++)
        {
            var ship = transform.GetChild(i).GetComponent<ParentShip>();
            if (ship != null && !ship.IsDestroyed)
                granted |= ship.AddBarrier(ShipBarrierType.Temporary, health) > 0f;
        }
        return granted;
    }

    internal void Clear(bool includePermanent)
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            var ship = transform.GetChild(i).GetComponent<ParentShip>();
            if (ship == null) continue;
            ship.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
            if (includePermanent) ship.RemoveBarrier(ShipBarrierType.Permanent, float.MaxValue);
        }
    }

    private float GetTemporaryHealth(bool maximum)
    {
        double total = 0d;
        for (int i = 0; i < transform.childCount; i++)
        {
            var ship = transform.GetChild(i).GetComponent<ParentShip>();
            if (ship == null) continue;
            float temporary = ship.GetBarrier(ShipBarrierType.Temporary);
            if (temporary > 0f)
                total += maximum ? Mathf.Max(temporary, ship.GetComponent<ExtraHealthPassive>().MaximumExtraHealth) : temporary;
        }
        return (float)Math.Min(total, float.MaxValue);
    }
}
