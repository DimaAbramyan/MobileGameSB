using UnityEngine;

public partial class ParentShip
{
    internal Camera RunBuffGameplayCamera => teamLevelOwner?.GameplayCamera;
    private float runBuffShieldBonus;
    private float runBuffHullBonus;
    private float runBuffHullMultiplier = 1f;
    private float runBuffShieldMultiplier = 1f;
    private int selfAssemblyMetal;

    internal int SelfAssemblyMetal => selfAssemblyMetal;

    internal void CreditSelfAssembly(int metal, int threshold, float barrierPerTrigger)
    {
        if (IsDestroyed) return;
        long total = (long)selfAssemblyMetal + metal;
        long triggers = total / threshold;
        selfAssemblyMetal = (int)(total % threshold);
        if (triggers > 0)
            AddBarrier(ShipBarrierType.Temporary, (float)System.Math.Min((double)triggers * barrierPerTrigger, float.MaxValue));
    }

    internal void ResetSelfAssembly() => selfAssemblyMetal = 0;

    internal void SetRunBuffVitalMultipliers(float hull, float shield)
    {
        if (runBuffHullMultiplier == hull && runBuffShieldMultiplier == shield) return;
        float previousHull = MaximumHealthPoints;
        float previousShield = MaximumShieldPoints;
        runBuffHullMultiplier = hull;
        runBuffShieldMultiplier = shield;
        if (previousHull > 0f)
            CurrentHealthPoints = Mathf.Min(CurrentHealthPoints, MaximumHealthPoints);
        if (previousShield > 0f) CurrentShieldPoints = (CurrentShieldPoints / previousShield) * MaximumShieldPoints;
        OnMaxHealthChanged?.Invoke(MaximumHealthPoints);
        OnMaxShieldChanged?.Invoke(MaximumShieldPoints);
    }
    internal static float RevivalInvulnerabilityDuration => HitInvulnerabilityDuration;
    public float RunFireRateMultiplier => RunSlot >= 0 && runBuffs != null ? runBuffs.FireRateMultiplier : 1f;
    internal float RunDynamicFireRateMultiplier => RunOverdriveMultiplier
        * (runBuffs?.GetRetaliationMultiplier(this) ?? 1f)
        * (teamLevelOwner != null ? teamLevelOwner.GrazingWeaponFireRate : 1f);

    internal void CreditRunBuffGrazingCharge() => runBuffs?.RecordGrazingCharge(this);

    internal float RunOverdriveMultiplier
    {
        get
        {
            if (RunSlot < 0 || runBuffs == null || IsDestroyed) return 1f;
            float multiplier = runBuffs.Modifiers.OverdriveFireRate;
            return multiplier > 1f && ActiveAbility != null && ActiveAbility.IsRecovering ? multiplier : 1f;
        }
    }

    internal void NotifyRunBuffAbilityActivated(UltimateAbilityMode mode)
    {
        if (RunSlot >= 0) runBuffs?.OnActiveAbilitySucceeded(this, mode);
    }

    internal RunBuffModifiers WeaponRunModifiers => RunSlot >= 0 && runBuffs != null ? runBuffs.Modifiers : RunBuffModifiers.Identity;
    public float RunAbilityCooldownMultiplier => (RunSlot >= 0 && runBuffs != null ? runBuffs.AbilityCooldownMultiplier : 1f)
        * (teamLevelOwner != null ? teamLevelOwner.GrazingCooldownFactor : 1f);
    internal int RunAbilityCharges => RunSlot >= 0 && runBuffs != null ? runBuffs.Modifiers.AbilityCharges : 0;
    internal int RunOverclockCharges => RunSlot >= 0 && runBuffs != null ? runBuffs.Modifiers.OverclockCharges : 0;
    internal float RunOverclockInterval => RunSlot >= 0 && runBuffs != null ? runBuffs.Modifiers.OverclockInterval : 0f;
    internal float RunActiveAbilityDamageMultiplier => RunSlot >= 0 && runBuffs != null ? runBuffs.Modifiers.AbilityDamage : 1f;
    public float RunHullRegenerationMultiplier => (RunSlot >= 0 && runBuffs != null ? runBuffs.HullRegenerationMultiplier : 1f)
        * (teamLevelOwner != null ? teamLevelOwner.GrazingHullRecovery : 1f);
    public float RunShieldRegenerationMultiplier => (RunSlot >= 0 && runBuffs != null ? runBuffs.ShieldRegenerationMultiplier : 1f)
        * (teamLevelOwner != null ? teamLevelOwner.GrazingShieldRecovery : 1f);
    public float RunPickupRadiusMultiplier => RunSlot >= 0 && runBuffs != null ? runBuffs.PickupRadiusMultiplier : 1f;
    internal float TimedPickupExtension => runBuffs?.Modifiers.TimedPickupExtension ?? 0f;
    internal float RunWeaponDamageMultiplier => runBuffs?.GetWeaponDamageMultiplier(RunSlot) ?? 1f;
    internal float ReserveCrystallization(float amount, float permanent)
        => runBuffs?.ReserveCrystallization(this, amount, permanent) ?? 0f;

    internal float RunBarrierDamageMultiplier
    {
        get
        {
            float perUnit = WeaponRunModifiers.BarrierDamagePerUnit;
            return perUnit > 0f
                ? 1f + perUnit * Mathf.Min(EnergyOverloadRunBuff.BarrierUnitsForMaximum, barriers?.BarrierHealth ?? 0f)
                : 1f;
        }
    }

    public float GetRunOutgoingDamageMultiplier(EnemyDamageType type)
        => RunSlot >= 0 && runBuffs != null ? runBuffs.GetOutgoingDamageMultiplier(type) : 1f;

    internal void SetRunBuffHullBonus(float value)
    {
        float added = value - runBuffHullBonus;
        if (Mathf.Approximately(added, 0f)) return;
        runBuffHullBonus = value;
        AddMaxHealthPoints(added);
    }

    internal void SetRunBuffShieldBonus(float value)
    {
        float added = value - runBuffShieldBonus;
        if (Mathf.Approximately(added, 0f)) return;
        runBuffShieldBonus = value;
        AddMaxShieldPoints(added);
    }
    private readonly System.Collections.Generic.List<ActiveAbility> grazingRecoveryAbilities = new();

    internal void ApplyRunBuffRecoveryChange(float previous, float current)
    {
        GetComponents(grazingRecoveryAbilities);
        foreach (var ability in grazingRecoveryAbilities) ability.ApplyRunBuffRecoveryChange(previous, current);
    }
}

public abstract partial class ActiveAbility
{
    internal void ApplyRunBuffRecoveryChange(float previous, float current)
    {
        float ratio = current / previous;
        cooldownTimer *= ratio;
        toggleRechargeElapsed *= ratio;
    }
}

public partial class PlayerController
{
    internal void ApplyPartnerAbilityRecovery(ParentShip source, float fraction)
        => shipSelect.ApplyPartnerAbilityRecovery(source, fraction);
    internal bool HasRunBuffTeam => shipSelect != null && shipSelect.HasRunBuffTeam;
    internal void UpdateSelfAssemblyThreshold(int threshold, float barrier)
        => shipSelect?.UpdateSelfAssemblyThreshold(threshold, barrier);
    internal void ResetSelfAssembly() => shipSelect?.ResetSelfAssembly();
    internal bool HasRunBuffLaserWeapon => shipSelect.HasRunBuffLaserWeapon;
    internal bool HasMatchingRunBuffAbility(RunBuffDefinition definition) => shipSelect.HasMatchingRunBuffAbility(definition);
    internal bool HasMatchingRunBuffAbility(RunBuffDefinition definition, RunBuffState state)
        => shipSelect.HasMatchingRunBuffAbility(definition, state);
    internal bool CanReviveRunBuffTeam => HasRunBuffTeam && shipSelect.IsRunBuffTeamDefeated;
    internal void ApplyRunBuffShields(float first, float second) => shipSelect.ApplyRunBuffShields(first, second);
    internal void ApplyRunBuffHulls(float first, float second) => shipSelect.ApplyRunBuffHulls(first, second);
    internal void ApplyRunBuffRecoveryChange(float previous, float current) => shipSelect.ApplyRunBuffRecoveryChange(previous, current);
    internal void ApplyRunBuffVitalMultipliers(float hull, float shield) => shipSelect.ApplyRunBuffVitalMultipliers(hull, shield);
    internal void ForceRunBuffDefeat()
    {
        if (shipSelect == null) return;
        foreach (var ship in shipSelect.RunShips)
            if (ship != null) ship.Dying();
    }

    internal void ReviveRunBuffTeam()
    {
        // Existing OnDisable/RestartRecovery release ability state; clear only transient combat timers,
        // not external action-lock leases (e.g. tutorial/UI restrictions).
        controlsLockedUntil = shipSwitchLockedUntil = 0f;
        knockbackVelocity = Vector2.zero;
        CancelGameplayInput();
        shipSelect.ReviveRunBuffTeam();
        SetTeamDamageInvulnerableForSeconds(ParentShip.RevivalInvulnerabilityDuration);
        OnTeamShipsRevived?.Invoke();
    }
}

public partial class ShipSelect
{
    internal void UpdateSelfAssemblyThreshold(int threshold, float barrier)
    {
        foreach (var visual in shipVisuals)
            visual.Ship?.CreditSelfAssembly(0, threshold, barrier);
    }

    internal void ResetSelfAssembly()
    {
        foreach (var visual in shipVisuals)
            visual.Ship?.ResetSelfAssembly();
    }

    internal void ApplyPartnerAbilityRecovery(ParentShip source, float fraction)
    {
        var first = shipVisuals[0].Ship;
        var second = shipVisuals[1].Ship;
        var partner = source == first ? second : source == second ? first : null;
        if (partner != null && !partner.IsDestroyed)
            partner.ActiveAbility?.ReduceRemainingRecoveryFraction(fraction);
    }

    internal bool HasRunBuffLaserWeapon
    {
        get
        {
            foreach (var visual in shipVisuals)
                if (visual.Ship != null && visual.Ship.TryGetComponent<WeaponController>(out var controller))
                    foreach (var weapon in controller.weapons)
                        if (weapon is ContinuousBeamWeapon) return true;
            return false;
        }
    }

    internal void ApplyGrazingHitboxScale(float scale)
    {
        foreach (var visual in shipVisuals)
            if (visual.Ship != null) visual.Ship.ApplyGrazingHitboxScale(scale);
    }

    internal bool HasMatchingRunBuffAbility(RunBuffDefinition definition)
    {
        foreach (var visual in shipVisuals)
            if (visual.Ship != null && definition.CanOffer(visual.Ship.ActiveAbility)) return true;
        return false;
    }
    internal bool HasMatchingRunBuffAbility(RunBuffDefinition definition, RunBuffState state)
    {
        foreach (var visual in shipVisuals)
            if (visual.Ship != null && definition.CanOffer(visual.Ship.ActiveAbility, state)) return true;
        return false;
    }
    internal bool HasRunBuffTeam => shipVisuals.Count == 2 && shipVisuals[0].Ship != null && shipVisuals[1].Ship != null
        && shipVisuals[0].Ship.RunSlot >= 0 && shipVisuals[0].Ship.RunSlot < 2
        && shipVisuals[1].Ship.RunSlot == 1 - shipVisuals[0].Ship.RunSlot;
    internal bool IsRunBuffTeamDefeated => HasRunBuffTeam
        && shipVisuals[0].Ship.IsDestroyed && shipVisuals[1].Ship.IsDestroyed
        && defeatedShips.Contains(shipVisuals[0].Ship) && defeatedShips.Contains(shipVisuals[1].Ship);
    internal void ApplyRunBuffShields(float first, float second)
    {
        foreach (var visual in shipVisuals) visual.Ship.SetRunBuffShieldBonus(visual.Ship.RunSlot == 0 ? first : second);
    }
    internal void ApplyRunBuffHulls(float first, float second)
    {
        foreach (var visual in shipVisuals) visual.Ship.SetRunBuffHullBonus(visual.Ship.RunSlot == 0 ? first : second);
    }
    internal void ApplyRunBuffRecoveryChange(float previous, float current)
    {
        foreach (var visual in shipVisuals) visual.Ship.ApplyRunBuffRecoveryChange(previous, current);
    }
    internal void ApplyRunBuffVitalMultipliers(float hull, float shield)
    {
        foreach (var visual in shipVisuals) visual.Ship.SetRunBuffVitalMultipliers(hull, shield);
    }
    internal void ReviveRunBuffTeam()
    {
        var active = playerController.CurrentShip;
        ReviveDefeatedShips();
        foreach (var visual in shipVisuals) visual.Ship.GetComponent<WeaponController>()?.ResetRunBuffRevivalSuppression();
        ActivateShip(active != null ? active : shipVisuals[0].Ship);
    }
}

public partial class WeaponController
{
    internal void ResetRunBuffRevivalSuppression()
    {
        // A coroutine on a dead/inactive ship cannot release its old suppression request.
        StopAllCoroutines();
        shootingSuppressionRequests = 0;
    }
}
