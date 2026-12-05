using System;
using System.Collections.Generic;

// Part of InfiniteRunState: Wave Checkpoints own persistence and rollback of these values.
[Serializable]
public sealed class RunBuffState
{
    public int version = 2;
    public long randomDraws;
    public long evasionDraws;
    public int glassCannonDamagedSlots;
    public int emergencyShieldUsed;
    public int grazingBarrierFirst, grazingBarrierSecond;
    public float crystallizedFirst, crystallizedSecond;
    // Decimal text preserves every fractional metal bonus through JsonUtility checkpoints.
    public string metalBonusRemainder;
    public List<RunBuffProgress> buffs = new();
    internal int GetLevel(string id)
    {
        if (buffs != null)
            foreach (var progress in buffs)
                if (progress.id == id) return progress.level;
        return 0;
    }
    public RunBuffState Copy() => UnityEngine.JsonUtility.FromJson<RunBuffState>(UnityEngine.JsonUtility.ToJson(this));
    internal void ResetBattleCounters()
    {
        glassCannonDamagedSlots = emergencyShieldUsed = 0;
        crystallizedFirst = crystallizedSecond = 0f;
    }
    public bool TryGetMetalRemainder(out decimal value)
    {
        value = 0m;
        return string.IsNullOrEmpty(metalBonusRemainder)
            || decimal.TryParse(metalBonusRemainder, System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out value) && value >= 0m && value < 1m;
    }
}

[Serializable]
public sealed class RunBuffProgress
{
    public string id;
    public int level;
    public int remainingRevives;
    public long contractDeadline;
    public long evolutionFromLevel;
    public float[] shieldBySlot = new float[2];
    public float[] hullBySlot = new float[2];
    public bool HasNoHullBonus => hullBySlot == null || hullBySlot.Length == 0
        || hullBySlot.Length == 2 && hullBySlot[0] == 0f && hullBySlot[1] == 0f;
}

public struct RunBuffModifiers
{
    internal ReversalRunBuff Reversal;
    public float LensSideAngle, LensDamageMultiplier;
    public int LensReflections;

    public long GrazingCapacityBonus;
    public int GrazingCapacityMultiplier;
    public bool GrazingOverflow;
    public float GrazingDecayIntervalBonus, GrazingHitboxScale, GrazingBonusPerPoint, GrazingOverflowEfficiency;

    internal int GetGrazingCapacity(int baseCapacity)
    {
        long withConcentration = Math.Min(int.MaxValue, baseCapacity + GrazingCapacityBonus);
        return (int)Math.Min(int.MaxValue, withConcentration * GrazingCapacityMultiplier);
    }

    public float AbilityCooldown, FireRate, Hull, Shield;
    public float EvasionChance, EvasionFireRate, EvasionDuration;
    public float KineticDamage, PlasmaDamage, HullRegeneration, ShieldRegeneration, PickupRadius;
    public float ProjectileSpeed, WeaponRange, ProjectileSize, DamageRadius;
    public int AbilityCharges;
    public int OverclockCharges;
    public float OverclockInterval;
    public float AbilityDamage;
    public decimal MetalPickup;
    public bool ClearProjectilesOnShieldDamage, HasGlassCannon;
    public float HitProjectileClearRadius, IntactWeaponDamage, DamagedWeaponDamage;
    public float OverdriveFireRate, EnergyExchangeRegularReduction, EnergyExchangeChargeReduction;
    public float TimedPickupExtension;
    public int EmergencyBarrier, GrazingBarrierThreshold, ProjectileMetal;
    public float RetaliationFireRateBonus;
    public bool RestoreShieldOnBarrierBreak, UpgradeAbilityProjectileDestruction;
    public float BarrierDamagePerUnit;
    public int CrystallizationLimit;
    public static RunBuffModifiers Identity => new() { GrazingCapacityMultiplier = 1, GrazingHitboxScale = 1f, LensDamageMultiplier = 1f, AbilityCooldown = 1f, FireRate = 1f,
        Hull = 1f, Shield = 1f, EvasionFireRate = 1f, KineticDamage = 1f, PlasmaDamage = 1f, HullRegeneration = 1f, ShieldRegeneration = 1f,
        PickupRadius = 1f, MetalPickup = 1m, ProjectileSpeed = 1f, WeaponRange = 1f, ProjectileSize = 1f, DamageRadius = 1f,
        AbilityDamage = 1f, OverdriveFireRate = 1f, HitProjectileClearRadius = 1f, IntactWeaponDamage = 1f, DamagedWeaponDamage = 1f };
    public bool IsValid => GrazingCapacityBonus >= 0 && GrazingCapacityMultiplier >= 1
        && GrazingHitboxScale > 0f && GrazingHitboxScale <= 1f
        && float.IsFinite(GrazingDecayIntervalBonus) && GrazingDecayIntervalBonus >= 0f
        && GrazingBonusPerPoint >= 0f && GrazingBonusPerPoint <= 1f
        && GrazingOverflowEfficiency >= 0f && GrazingOverflowEfficiency <= 1f
        && float.IsFinite(AbilityCooldown) && AbilityCooldown > 0f
        && float.IsFinite(FireRate) && FireRate > 0f
        && float.IsFinite(Hull) && Hull >= 1f && float.IsFinite(Shield) && Shield >= 1f
        && float.IsFinite(KineticDamage) && KineticDamage > 0f && float.IsFinite(PlasmaDamage) && PlasmaDamage > 0f
        && float.IsFinite(HullRegeneration) && HullRegeneration > 0f && float.IsFinite(ShieldRegeneration) && ShieldRegeneration > 0f
        && float.IsFinite(PickupRadius) && PickupRadius > 0f && MetalPickup >= 1m
        && RunBuffLocale.ValidMultiplier(ProjectileSpeed) && RunBuffLocale.ValidMultiplier(WeaponRange)
        && RunBuffLocale.ValidMultiplier(ProjectileSize) && RunBuffLocale.ValidMultiplier(DamageRadius)
        && RunBuffLocale.ValidMultiplier(OverdriveFireRate)
        && EnergyExchangeRunBuff.IsValidReduction(EnergyExchangeRegularReduction)
        && EnergyExchangeRunBuff.IsValidReduction(EnergyExchangeChargeReduction)
        && float.IsFinite(TimedPickupExtension) && TimedPickupExtension >= 0f
        && RunBuffLocale.ValidMultiplier(HitProjectileClearRadius)
        && RunBuffLocale.ValidMultiplier(IntactWeaponDamage)
        && DamagedWeaponDamage >= .01f && DamagedWeaponDamage <= 1f
        && AbilityCharges >= 0 && RunBuffLocale.ValidMultiplier(AbilityDamage)
        && (OverclockCharges == 0 ? OverclockInterval == 0f
            : OverclockCharges > 0 && float.IsFinite(OverclockInterval) && OverclockInterval >= .01f);
}

public readonly struct ActiveRunBuff
{
    public RunBuffDefinition Definition { get; }
    public int Level { get; }
    public string Description { get; }
    public ActiveRunBuff(RunBuffDefinition definition, int level, string description = null)
    { Definition = definition; Level = level; Description = description ?? definition.Description; }
}

public sealed class RunBuffGrantContext
{
    private readonly RunBuffState state;
    private readonly int seed;
    public bool HasTeam { get; }
    internal int SelectedSlot { get; }
    public long CompletedLevels { get; }
    internal long CurrentLevel { get; }
    internal RunBuffGrantContext(RunBuffState state, int seed, bool hasTeam, long completedLevels, long currentLevel, int selectedSlot = -1)
    { this.state = state; this.seed = seed; HasTeam = hasTeam; CompletedLevels = completedLevels; CurrentLevel = currentLevel; SelectedSlot = selectedSlot; }

    public int NextTeamSlot()
    {
        if (SelectedSlot >= 0) return SelectedSlot;
        // Separate deterministic stream: buff draws cannot alter waves or UnityEngine.Random.
        var random = new InfiniteRandomStream(unchecked((ulong)(uint)seed
            ^ 0x52554E4255464653UL ^ (ulong)state.randomDraws++ * 0xD6E8FEB86659FD93UL));
        return (int)(random.Next() % 2);
    }
}
