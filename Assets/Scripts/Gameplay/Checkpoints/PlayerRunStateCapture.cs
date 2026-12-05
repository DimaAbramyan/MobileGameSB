using System;
using System.Collections.Generic;
using UnityEngine;

public partial class ParentShip
{
    public int RunSlot { get; internal set; } = -1;
    public string RunShipId { get; internal set; }
    internal ShipRunState CaptureRunState()
    {
        var state = new ShipRunState { slot = RunSlot, health = CurrentHealthPoints, shield = CurrentShieldPoints,
            maxHealth = baseBattleHull, maxShield = baseBattleShield, destroyed = IsDestroyed,
            runBuffShieldBonus = runBuffShieldBonus,
            runBuffHullBonus = runBuffHullBonus,
            selfAssemblyMetal = selfAssemblyMetal,
            healthRecoveryInProgress = healthRegeneration != null && healthRegeneration.CaptureRecoveryPhase(),
            shieldRecoveryInProgress = shieldRegeneration != null && shieldRegeneration.CaptureRecoveryPhase(),
            temporaryBarrier = GetBarrier(ShipBarrierType.Temporary),
            permanentBarrier = GetBarrier(ShipBarrierType.Permanent),
            invulnerability = Mathf.Max(0, damageInvulnerableUntil - Time.time),
            pickupInvulnerability = Mathf.Max(0, pickupInvulnerableUntil - Time.time),
            healthRegen = healthRegeneration != null ? healthRegeneration.CaptureRunElapsed() : 0,
            shieldRegen = shieldRegeneration != null ? shieldRegeneration.CaptureRunElapsed() : 0,
            ability = activeAbility != null ? activeAbility.CaptureRunState() : null };
        GetComponent<WeaponController>()?.CaptureRunState(state);
        if (buffMagnet != null) buffMagnet.CaptureRunState(state);
        foreach (var passive in GetComponents<PassiveAbility>())
            state.passives.Add(new ComponentRunState { type = passive.GetType().FullName, json = passive.CaptureRunState() });
        return state;
    }
    internal bool RestoreRunState(ShipRunState state)
    {
        var modifiers = RunSlot >= 0 && runBuffs != null ? runBuffs.Modifiers : RunBuffModifiers.Identity;
        runBuffHullMultiplier = modifiers.Hull;
        runBuffShieldMultiplier = modifiers.Shield;
        selfAssemblyMetal = state.selfAssemblyMetal;
        MaximumHealthPoints = state.maxHealth; MaximumShieldPoints = state.maxShield;
        runBuffShieldBonus = state.runBuffShieldBonus; // Already included in saved maximum; never grant it again.
        runBuffHullBonus = state.runBuffHullBonus;
        OnMaxHealthChanged?.Invoke(MaximumHealthPoints); OnMaxShieldChanged?.Invoke(MaximumShieldPoints);
        IsDestroyed = state.destroyed;
        SetHealthPoints(state.selfAssemblyHullBonus > 0f ? Mathf.Min(state.health, MaximumHealthPoints) : state.health);
        SetShieldPoints(state.shield);
        damageInvulnerableUntil = Time.time + state.invulnerability;
        pickupInvulnerableUntil = Time.time + state.pickupInvulnerability;
        barriers.RestoreBarriers((float)((double)state.temporaryBarrier + state.extraHealth), state.permanentBarrier);
        healthRegeneration?.RestoreRunElapsed(state.healthRegen);
        shieldRegeneration?.RestoreRunElapsed(state.shieldRegen);
        healthRegeneration?.RestoreRecoveryPhase(state.healthRecoveryInProgress);
        shieldRegeneration?.RestoreRecoveryPhase(state.shieldRecoveryInProgress);
        if (buffMagnet != null) buffMagnet.RestoreRunState(state);
        foreach (var passiveState in state.passives)
        {
            PassiveAbility found = null;
            foreach (var passive in GetComponents<PassiveAbility>())
                if (passive.GetType().FullName == passiveState.type) { found = passive; break; }
            if (found == null) return false;
            found.RestoreRunState(passiveState.json);
        }
        // Unity inline serialization materializes a missing ability as an empty object.
        if (state.ability != null && !string.IsNullOrEmpty(state.ability.type))
        {
            if (activeAbility == null || activeAbility.GetType().FullName != state.ability.type) return false;
            activeAbility.RestoreRunState(state.ability);
        }
        return GetComponent<WeaponController>()?.RestoreRunState(state) ?? state.weapons.Count == 0;
    }
}

public partial class PlayerController
{
    public IReadOnlyList<ShipSelectionCandidate> GetShipSelectionTeam(ContentCatalogService content, IReadOnlyList<SaveData> loadouts)
    {
        var result = new List<ShipSelectionCandidate>();
        foreach (var ship in shipSelect.RunShips)
        {
            var loadout = loadouts != null && (uint)ship.RunSlot < (uint)loadouts.Count ? loadouts[ship.RunSlot] : null;
            string name = loadout?.shipName;
            Sprite icon = null;
            if (loadout != null && content != null && content.TryGetHull(loadout.hullContentId, loadout.shipId, out var hull))
            {
                if (string.IsNullOrWhiteSpace(name)) name = hull.DisplayName;
                icon = hull.Icon;
            }
            if (string.IsNullOrWhiteSpace(name)) name = ShipSelection.Text("ship", ship.RunSlot + 1).GetLocalizedString();
            result.Add(new ShipSelectionCandidate(ship.RunShipId, ship, name, icon));
        }
        return result;
    }
    internal void ApplyEventVitals(PlayerRunState state)
    {
        foreach (var ship in shipSelect.RunShips)
        {
            var saved = state.ships[ship.RunSlot];
            if (saved.destroyed) continue;
            ship.SetHealthPoints(saved.health);
            ship.SetShieldPoints(saved.shield);
        }
    }

    internal void ApplyMerchantVitals(PlayerRunState state)
    {
        ApplyEventVitals(state);
        foreach (var ship in shipSelect.RunShips)
        {
            if (ship.IsDestroyed) continue;
            float added = state.ships[ship.RunSlot].permanentBarrier - ship.GetBarrier(ShipBarrierType.Permanent);
            if (added > 0) ship.AddBarrier(ShipBarrierType.Permanent, added);
        }
    }

    public PlayerRunState CaptureRunState()
    {
        double now = Time.timeAsDouble;
        if (grazingActive && grazingPoints.Tick(now, GrazingDecayInterval, GrazingPointsPerDecay))
            PublishGrazing();
        var ships = shipSelect.RunShips;
        var state = new PlayerRunState { position = transform.position, rotation = transform.rotation, teamLevel = teamBattleLevel,
            activeSlot = currentShip != null ? currentShip.RunSlot : -1,
            controlsLock = Mathf.Max(0, controlsLockedUntil - Time.time), switchLock = Mathf.Max(0, shipSwitchLockedUntil - Time.time),
            metalMultiplier = metalDropMultiplier, metalTime = Mathf.Max(0, metalDropMultiplierUntil - Time.time),
            grazingCount = grazingActive ? GrazingCount : 0,
            grazingDecayRemaining = grazingActive ? grazingPoints.Remaining(now) : 0f,
            grazingCooldownFactor = grazingActive ? grazingCooldownFactor : 0f,
            ships = new ShipRunState[ships.Count] };
        foreach (var ship in ships)
        {
            if (ship.RunSlot < 0 || ship.RunSlot >= ships.Count) throw new InvalidOperationException("Ship checkpoint slot is missing.");
            state.ships[ship.RunSlot] = ship.CaptureRunState();
        }
        foreach (var effect in Effects.ActiveEffects)
        {
            if (effect.Type is PlayerEffectType.SelfAssembly or PlayerEffectType.TeamBarrier) continue;
            state.effects.Add(new EffectRunState { type = effect.Type, scope = effect.Scope, polarity = effect.Polarity,
                ownerSlot = effect.Owner != null ? effect.Owner.RunSlot : -1, remaining = effect.RemainingDuration,
                totalDuration = effect.IsTimedPickup ? effect.TotalDuration : 0f,
                timed = effect.IsTimed, conditions = effect.EndConditions });
        }
        return state;
    }
    public bool RestoreRunState(PlayerRunState state)
    {
        var ships = shipSelect.RunShips;
        if (state == null || state.ships.Length != ships.Count) return false;
        if (grazingActive)
        {
            RefreshGrazingBuffs(adjustRecovery: false);
            grazingPoints.Restore(state.grazingCount, Mathf.Min(state.grazingDecayRemaining, GrazingDecayInterval),
                Time.timeAsDouble, GrazingStorageCapacity);
            PublishGrazing(adjustRecovery: false);
        }
        transform.position = state.position; transform.rotation = state.rotation;
        SetTeamBattleLevel(state.teamLevel);
        foreach (var ship in ships)
        {
            if (ship.RunSlot < 0 || ship.RunSlot >= state.ships.Length) return false;
            var saved = state.ships[ship.RunSlot];
            ship.IsRunDestroyed(saved.destroyed);
        }
        if (!shipSelect.RestoreRunSelection(state.activeSlot)) return false;
        Effects.ClearForRunRestore();
        foreach (var ship in ships)
            if (!ship.RestoreRunState(state.ships[ship.RunSlot])) return false;
        foreach (var effect in state.effects)
        {
            ParentShip effectOwner = null;
            foreach (var ship in ships) if (ship.RunSlot == effect.ownerSlot) effectOwner = ship;
            if (effect.type == PlayerEffectType.TeamBarrier || effect.timed && effect.remaining <= 0f) continue;
            var restored = Effects.ApplyOrRefresh(effect.type, effect.polarity, effect.scope, effectOwner,
                effect.timed ? effect.remaining : 0, effect.conditions, effectOwner?.ActiveAbility);
            if (!effect.timed) continue;
            restored?.RestoreTotalDuration(effect.totalDuration);
            // Old checkpoints stored pickup and hit protection in the same ship timer.
            if (effect.totalDuration == 0f && effect.type == PlayerEffectType.TeamInvulnerability
                && effect.scope == PlayerEffectScope.Team)
                foreach (var ship in ships)
                    if (!ship.IsDestroyed && state.ships[ship.RunSlot].invulnerability > 0f)
                        ship.ApplyPickupInvulnerability(Mathf.Min(effect.remaining, state.ships[ship.RunSlot].invulnerability));
        }
        if (grazingActive && state.grazingCooldownFactor > 0f && state.grazingCooldownFactor != grazingCooldownFactor)
            shipSelect.ApplyRunBuffRecoveryChange(state.grazingCooldownFactor, grazingCooldownFactor);
        // Old checkpoints contained one shared pool. Transfer it once to the saved active ship.
        if (state.barrierHealth > 0f) currentShip.AddBarrier(ShipBarrierType.Temporary, state.barrierHealth);
        controlsLockedUntil = Time.time + state.controlsLock; shipSwitchLockedUntil = Time.time + state.switchLock;
        metalDropMultiplier = state.metalMultiplier; metalDropMultiplierUntil = Time.time + state.metalTime;
        CancelGameplayInput();
        return true;
    }
}

public partial class ParentShip { internal void IsRunDestroyed(bool destroyed) => IsDestroyed = destroyed; }
public partial class ShipSelect
{
    internal List<ParentShip> RunShips
    {
        get { var result = new List<ParentShip>(shipVisuals.Count); foreach (var visual in shipVisuals) result.Add(visual.Ship); return result; }
    }
    internal bool RestoreRunSelection(int activeSlot)
    {
        defeatedShips.Clear();
        ParentShip active = null;
        foreach (var visual in shipVisuals)
        {
            var ship = visual.Ship;
            if (ship.IsDestroyed) { defeatedShips.Add(ship); visual.Hide(); ship.gameObject.SetActive(false); }
            else { ship.gameObject.SetActive(true); if (ship.RunSlot == activeSlot) active = ship; }
        }
        if (active == null) return false;
        ActivateShip(active);
        return true;
    }
}

public partial class WeaponController
{
    internal void CaptureRunState(ShipRunState state)
    {
        state.reloadMultiplier = reloadMultiplier; state.fireMultiplier = temporaryFireRateMultiplier;
        state.fireTime = Mathf.Max(0, temporaryFireRateMultiplierUntil - Time.time);
        foreach (var weapon in battleWeapons)
            if (weapon != null) state.weapons.Add(weapon.CaptureRunState(RelativePath(weapon.transform, parentShip.transform)));
    }
    internal bool RestoreRunState(ShipRunState state)
    {
        reloadMultiplier = state.reloadMultiplier; temporaryFireRateMultiplier = state.fireMultiplier;
        temporaryFireRateMultiplierUntil = Time.time + state.fireTime;
        if (state.weapons.Count != battleWeapons.Count) return false;
        foreach (var saved in state.weapons)
        {
            Weapon found = null;
            foreach (var weapon in battleWeapons)
                if (weapon != null && weapon.GetType().FullName == saved.type
                    && (!string.IsNullOrEmpty(saved.contentId) ? weapon.RunContentId == saved.contentId
                        : RelativePath(weapon.transform, parentShip.transform) == saved.path)) { found = weapon; break; }
            if (found == null) return false;
            found.RestoreRunState(saved);
        }
        return true;
    }
    private static string RelativePath(Transform item, Transform root)
    { string path = item.name; while (item.parent != null && item.parent != root) { item = item.parent; path = item.name + "/" + path; } return path; }
}
public partial class Weapon
{
    public string RunContentId { get; internal set; }
    internal WeaponRunState CaptureRunState(string path) => new() { path = path, type = GetType().FullName, contentId = RunContentId,
        reload = currentReloadTime, sweepElapsed = Time.time - sweepStartTime, burstDelay = burstDelayRemaining,
        burstMultiplier = burstReloadMultiplier, burstVolleys = remainingBurstVolleys, fanGroup = fanFireGroupIndex };
    internal void RestoreRunState(WeaponRunState state)
    {
        currentReloadTime = state.reload; sweepStartTime = Time.time - state.sweepElapsed;
        burstDelayRemaining = state.burstDelay; burstReloadMultiplier = state.burstMultiplier;
        remainingBurstVolleys = state.burstVolleys; fanFireGroupIndex = state.fanGroup;
    }
}
public abstract partial class ActiveAbility
{
    internal AbilityRunState CaptureRunState()
    {
        SynchronizeRunCharges();
        return new AbilityRunState { type = GetType().FullName, cooldown = cooldownTimer,
        toggleTime = toggleTimeRemaining, toggleRecharge = toggleRechargeElapsed, charges = CurrentCharges,
        toggleActive = toggleIsActive, activationInterval = ActivationIntervalRemaining, extra = CaptureRunActivity() };
    }
    internal void RestoreRunState(AbilityRunState state)
    {
        HasRestoredRecoveryState = true;
        appliedOverclock = IsOverclocked;
        if (owner != null && !owner.IsDestroyed && gameObject.activeInHierarchy) RestoreRunActivity(state.extra);
        cooldownTimer = state.cooldown; toggleTimeRemaining = state.toggleTime; toggleRechargeElapsed = state.toggleRecharge;
        activationIntervalRemaining = IsOverclocked ? Mathf.Clamp(state.activationInterval, 0f, owner.RunOverclockInterval) : 0f;
        appliedRunCharges = RunChargeBonus;
        currentCharges = Mathf.Clamp(state.charges, 0, MaxCharges);
        toggleIsActive = state.toggleActive && owner != null && !owner.IsDestroyed; activeToggleOwner = toggleIsActive ? owner : null;
    }
    protected virtual string CaptureRunActivity() => string.Empty;
    protected virtual void RestoreRunActivity(string state) { }
}
public abstract partial class PassiveAbility
{
    public virtual string CaptureRunState() => string.Empty;
    public virtual void RestoreRunState(string state) { }
}
public partial class HealthRegeneration
{
    internal bool CaptureRecoveryPhase() => recoveryInProgress;
    internal void RestoreRecoveryPhase(bool value) { recoveryInProgress = value; UpdateCooldownProgress(); }
    internal float CaptureRunElapsed() => ElapsedTime;
    internal void RestoreRunElapsed(float elapsed)
    { lastDamageTime = Time.time - elapsed; pauseStartedAt = Time.time; UpdateCooldownProgress(); }
}
public partial class ShieldRegeneration
{
    internal bool CaptureRecoveryPhase() => recoveryInProgress;
    internal void RestoreRecoveryPhase(bool value) { recoveryInProgress = value; UpdateCooldownProgress(); }
    internal float CaptureRunElapsed() => Time.time - lastDamageTime;
    internal void RestoreRunElapsed(float elapsed) { lastDamageTime = Time.time - elapsed; UpdateCooldownProgress(); }
}
public partial class Magnite
{
    internal void CaptureRunState(ShipRunState state)
    { state.magnetMultiplier = temporaryRadiusMultiplier; state.magnetTime = Mathf.Max(0, temporaryRadiusMultiplierUntil - Time.time); }
    internal void RestoreRunState(ShipRunState state)
    { temporaryRadiusMultiplier = state.magnetMultiplier; temporaryRadiusMultiplierUntil = Time.time + state.magnetTime; SyncMagnetZoneRadius(); }
}
