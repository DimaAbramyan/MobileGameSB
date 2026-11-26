using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class WaveCheckpointData
{
    public Game.Infrastructure.Analytics.RunAnalyticsSnapshot analytics;
    public int version = 1;
    public string runId;
    // Missing field in old checkpoints is Classic (0). Ship state is shared by both modes.
    public BattleMode mode;
    public InfiniteRunState infinite;
    public BattleAnomalySnapshot anomalies;
    public int levelId, waveIndex, seed;
    public LevelDifficulty difficulty;
    public string waveName;
    public SaveData[] loadouts;
    public PlayerRunState player;
    public ResourceSaveData loot = new();
    public float points, maxPoints, bonuses, maxBonuses;
}
[Serializable]
public sealed class PlayerRunState
{
    public Vector3 position;
    public Quaternion rotation = Quaternion.identity;
    public int activeSlot, teamLevel;
    public float controlsLock, switchLock, metalMultiplier, metalTime, barrierHealth, barrierMaximum;
    public ShipRunState[] ships;
    public List<EffectRunState> effects = new();
    public float[] grazingRemaining;
    public float grazingCooldownFactor;

    internal void ScaleAbilityRecovery(float previous, float current)
    {
        if (previous <= 0f || previous == current) return;
        float ratio = current / previous;
        foreach (var ship in ships)
        {
            if (ship.ability == null) continue;
            ship.ability.cooldown *= ratio;
            ship.ability.toggleRecharge *= ratio;
        }
    }
}
[Serializable]
public sealed class ShipRunState
{
    public int slot;
    public float health, shield, maxHealth, maxShield, extraHealth, invulnerability;
    public float pickupInvulnerability;
    public float runBuffShieldBonus;
    public float runBuffHullBonus;
    public int selfAssemblyMetal;
    public float selfAssemblyHullBonus;
    public bool healthRecoveryInProgress, shieldRecoveryInProgress;
    public float healthRegen, shieldRegen, reloadMultiplier, fireMultiplier, fireTime, magnetMultiplier, magnetTime;
    public bool destroyed;
    public AbilityRunState ability;
    public List<ComponentRunState> passives = new();
    public List<WeaponRunState> weapons = new();
}
[Serializable]
public sealed class AbilityRunState
{
    public string type, extra;
    public float cooldown, toggleTime, toggleRecharge, activationInterval;
    public int charges;
    public bool toggleActive;
}
[Serializable]
public sealed class WeaponRunState
{
    public string path, type, contentId;
    public float reload, sweepElapsed, burstDelay, burstMultiplier;
    public int burstVolleys, fanGroup;
}
[Serializable]
public sealed class ComponentRunState { public string path, type, json; }
[Serializable]
public sealed class EffectRunState
{
    public PlayerEffectType type;
    public PlayerEffectPolarity polarity;
    public PlayerEffectScope scope;
    public PlayerEffectEndCondition conditions;
    public int ownerSlot = -1;
    public float remaining, totalDuration;
    public bool timed;
}
