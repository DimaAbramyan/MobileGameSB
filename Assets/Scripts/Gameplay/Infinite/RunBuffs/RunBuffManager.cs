using System;
using System.Collections.Generic;

// Project-scoped facade over the current Infinite state, not an independent save/stat system.
public sealed class RunBuffManager : IDisposable
{
    private readonly InfiniteRunService run;
    private PlayerController team;
    private InfiniteRunState boundRun;
    private RunBuffState cachedState;
    private RunBuffModifiers modifiers = RunBuffModifiers.Identity;
    private bool reviving;
    public event Action Changed;
    public RunBuffCatalog Catalog => run.Configuration.runBuffCatalog;
    public bool IsActive => LevelLoader.SelectedMode == BattleMode.Infinite && run.Current != null
        && (run.Current.phase == InfiniteRunPhase.Playing || run.Current.phase == InfiniteRunPhase.LevelCompleted
            || run.Current.phase == InfiniteRunPhase.BetweenLevels);
    private RunBuffState State => IsActive ? run.Current.runBuffs : null;
    public float AbilityCooldownMultiplier { get { RefreshModifiers(); return modifiers.AbilityCooldown; } }
    public float FireRateMultiplier
    {
        get
        {
            RefreshModifiers();
            return modifiers.EvasionFireRate > 1f && HasTeam
                && team.Effects.HasEffect(PlayerEffectType.EvasiveReflex, PlayerEffectScope.Team)
                ? modifiers.FireRate * modifiers.EvasionFireRate : modifiers.FireRate;
        }
    }

    internal RunBuffModifiers Modifiers { get { RefreshModifiers(); return modifiers; } }

    internal bool TryEvade(ParentShip ship)
    {
        if (ship.RunSlot < 0 || !HasTeam || team.CurrentShip != ship) return false;
        RefreshModifiers();
        var state = State;
        if (state == null || modifiers.EvasionChance <= 0f || state.evasionDraws == long.MaxValue) return false;
        var random = new InfiniteRandomStream(unchecked((ulong)(uint)run.Current.runSeed
            ^ 0x45564153494F4EUL ^ (ulong)state.evasionDraws++ * 0xD6E8FEB86659FD93UL));
        if (random.Unit() >= modifiers.EvasionChance) return false;

        team.Effects.ApplyOrRefresh(PlayerEffectType.EvasiveReflex, PlayerEffectPolarity.Positive,
            PlayerEffectScope.Team, null, modifiers.EvasionDuration);
        return true;
    }
    public float HullRegenerationMultiplier { get { RefreshModifiers(); return modifiers.HullRegeneration; } }
    public float ShieldRegenerationMultiplier { get { RefreshModifiers(); return modifiers.ShieldRegeneration; } }
    public float PickupRadiusMultiplier { get { RefreshModifiers(); return modifiers.PickupRadius; } }
    public float GetOutgoingDamageMultiplier(EnemyDamageType type)
    {
        RefreshModifiers();
        return type == EnemyDamageType.Kinetick ? modifiers.KineticDamage
            : type == EnemyDamageType.Plazma ? modifiers.PlasmaDamage : 1f;
    }
    public int RevivalCharges
    {
        get { int result = 0; if (State?.buffs != null) foreach (var buff in State.buffs) result += buff.remainingRevives; return result; }
    }

    public RunBuffManager(InfiniteRunService run)
    {
        this.run = run;
        run.StateChanged += OnRunChanged;
        run.BetweenLevelsEntered += ResetSelfAssemblyBattle;
        run.BattleStarted += RefreshSelfAssemblyForBattle;
    }
    public IReadOnlyList<RunBuffDefinition> GetAvailableBuffs() => Catalog.Definitions;
    public bool CanOffer(RunBuffDefinition definition) =>
        definition != null && definition.SupportsMode(LevelLoader.SelectedMode)
        && (!definition.RequiresTwoShips || HasTeam)
        && GetLevel(definition.Id) < definition.MaximumLevel
        && (definition.CanOffer(null) || HasTeam && team.HasMatchingRunBuffAbility(definition));

    internal void OnActiveAbilitySucceeded(ParentShip ship, UltimateAbilityMode sourceMode)
    {
        if (run.Current?.phase != InfiniteRunPhase.Playing || !HasTeam || ship.IsDestroyed) return;
        var stats = Modifiers;
        float reduction = sourceMode == UltimateAbilityMode.Charges
            ? stats.EnergyExchangeChargeReduction : stats.EnergyExchangeRegularReduction;
        if (reduction > 0f) team.ApplyPartnerAbilityRecovery(ship, reduction);
    }

    internal void RecordHullDamage(int slot)
    {
        if ((uint)slot >= 2 || run.Current?.phase != InfiniteRunPhase.Playing || !Modifiers.HasGlassCannon) return;
        State.glassCannonDamagedSlots |= 1 << slot;
    }

    internal float GetWeaponDamageMultiplier(int slot)
    {
        if ((uint)slot >= 2 || run.Current?.phase != InfiniteRunPhase.Playing || !Modifiers.HasGlassCannon) return 1f;
        return (State.glassCannonDamagedSlots & (1 << slot)) != 0
            ? modifiers.DamagedWeaponDamage : modifiers.IntactWeaponDamage;
    }
    public int GetLevel(string id) => State?.GetLevel(id) ?? 0;
    public string Describe(RunBuffDefinition definition)
    {
        if (State?.buffs != null) foreach (var progress in State.buffs)
            if (progress.id == definition.Id) return definition.ActiveDescription(progress, run.CompletedLevels);
        return definition.Description;
    }

    public IReadOnlyList<ActiveRunBuff> GetActiveBuffs()
    {
        var result = new List<ActiveRunBuff>();
        if (State?.buffs != null) foreach (var progress in State.buffs)
            if (Catalog.TryGet(progress.id, out var definition)) result.Add(new ActiveRunBuff(definition, progress.level, definition.ActiveDescription(progress, run.CompletedLevels)));
        return result.AsReadOnly();
    }
    public void BindTeam(PlayerController player)
    {
        DetachTeam();
        team = player; boundRun = run.Current;
        if (team != null) team.OnCurrentShipChanged += RefreshSelfAssemblyHud;
        SynchronizeVitals();
        RefreshSelfAssemblyHud(team?.CurrentShip);
    }

    public void UnbindTeam(PlayerController player)
    {
        if (team == player) DetachTeam();
    }

    private void DetachTeam()
    {
        if (team != null)
        {
            team.OnCurrentShipChanged -= RefreshSelfAssemblyHud;
            team.Effects.Remove(PlayerEffectType.SelfAssembly, PlayerEffectScope.Team);
        }
        team = null;
        boundRun = null;
    }
    private bool HasTeam => team != null && boundRun == run.Current && team.HasRunBuffTeam;

    public bool TryGrant(string id, out string reason)
    {
        reason = "Run Buffs require an active Infinite run.";
        if (!IsActive || reviving) return false;
        if (Catalog == null || !Catalog.Validate(out reason)) return false;
        reason = "Unknown Run Buff ID: " + id;
        if (!Catalog.TryGet(id, out var definition)) return false;
        reason = "Run Buff level limit reached.";
        if (GetLevel(id) >= definition.MaximumLevel) return false;
        reason = "No ship in the team has a compatible active ability.";
        if (!CanOffer(definition)) return false;
        if (!Catalog.TryAdvance(definition, State, run.Current.runSeed, HasTeam, run.CompletedLevels,
            run.Current.currentLevelIndex, out var draft, out reason)) return false;
        ApplyRewardState(draft);
        return true;
    }

    internal void ApplyRewardState(RunBuffState state)
    {
        float oldCooldown = AbilityCooldownMultiplier;
        int oldSelfAssemblyLevel = GetLevel(SelfAssemblyRunBuff.Key);
        run.Current.runBuffs = state;
        float newCooldown = AbilityCooldownMultiplier;
        if (HasTeam && oldCooldown != newCooldown) team.ApplyRunBuffRecoveryChange(oldCooldown, newCooldown);
        SynchronizeVitals();
        if (team != null && run.Current.phase == InfiniteRunPhase.Playing
            && oldSelfAssemblyLevel != GetLevel(SelfAssemblyRunBuff.Key)
            && TryGetSelfAssembly(out var selfAssembly, out int threshold))
        {
            team.UpdateSelfAssemblyThreshold(threshold, selfAssembly.HealthPerTrigger);
            RefreshSelfAssemblyForBattle();
        }
        Changed?.Invoke();
    }

    public float GetShieldBonus(int slot)
    {
        float total = 0;
        if (slot < 0 || slot > 1) return 0;
        if (State?.buffs != null) foreach (var progress in State.buffs) total += progress.shieldBySlot[slot];
        return total;
    }
    public float GetHullBonus(int slot)
    {
        float total = 0f;
        if (slot < 0 || slot > 1) return 0f;
        if (State?.buffs != null) foreach (var progress in State.buffs)
            if (progress.hullBySlot?.Length == 2) total += progress.hullBySlot[slot];
        return total;
    }
    private void SynchronizeVitals()
    {
        if (!HasTeam || !IsActive) return;
        RefreshModifiers();
        team.ApplyRunBuffShields(GetShieldBonus(0), GetShieldBonus(1));
        team.ApplyRunBuffHulls(GetHullBonus(0), GetHullBonus(1));
        team.ApplyRunBuffVitalMultipliers(modifiers.Hull, modifiers.Shield);
    }
    public bool TryCollectMetalPickup(PlayerResourceWallet wallet, int baseAmount, out string reason)
        => TryCollectMetalPickup(wallet, baseAmount, out reason, team?.CurrentShip);

    internal bool TryCollectMetalPickup(PlayerResourceWallet wallet, int baseAmount, out string reason, ParentShip collector)
    {
        reason = "Metal pickup cannot be collected while the wallet is read-only.";
        if (wallet == null || wallet.PersistenceStatus == SavePersistenceStatus.ReadOnly || baseAmount <= 0) return false;
        if (!IsActive) { wallet.Add(ResourceKind.Metal, baseAmount); reason = null; return true; }
        RefreshModifiers();
        var state = run.Current.runBuffs ??= new RunBuffState();
        reason = "Invalid fractional metal bonus in run state.";
        if (!state.TryGetMetalRemainder(out decimal remainder)) return false;
        decimal total;
        try { total = checked(baseAmount * modifiers.MetalPickup + remainder); }
        catch (OverflowException) { reason = "Metal pickup exceeds numeric capacity."; return false; }
        decimal whole = decimal.Truncate(total);
        reason = "Metal pickup exceeds the existing wallet's integer capacity.";
        if (whole > int.MaxValue - wallet.Metal) return false;
        var currentBattle = run.Current.phase is InfiniteRunPhase.Playing or InfiniteRunPhase.LevelCompleted
            ? run.Current : null;
        if (currentBattle != null && whole > long.MaxValue - currentBattle.levelMetalCollected)
        { reason = "Battle metal total exceeds numeric capacity."; return false; }

        // Commit before wallet callbacks so another pickup cannot reuse this remainder.
        state.metalBonusRemainder = (total - whole).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (currentBattle != null) currentBattle.levelMetalCollected += (int)whole;
        wallet.Add(ResourceKind.Metal, (int)whole);
        if (whole > 0 && collector != null && !collector.IsDestroyed && team != null && team.IsTeamShip(collector)
            && ReferenceEquals(run.Current, currentBattle) && run.Current?.phase == InfiniteRunPhase.Playing
            && TryGetSelfAssembly(out var selfAssembly, out int threshold))
        {
            collector.CreditSelfAssembly((int)whole, threshold, selfAssembly.HealthPerTrigger);
            RefreshSelfAssemblyHud(team.CurrentShip);
        }
        reason = null; return true;
    }
    private bool TryGetSelfAssembly(out SelfAssemblyRunBuff selfAssembly, out int threshold)
    {
        selfAssembly = null;
        threshold = 0;
        int level = GetLevel(SelfAssemblyRunBuff.Key);
        if (level == 0 || !Catalog.TryGet(SelfAssemblyRunBuff.Key, out var definition)
            || definition is not SelfAssemblyRunBuff configured || !configured.IsConfigured) return false;
        selfAssembly = configured;
        threshold = configured.MetalThreshold(level);
        return true;
    }

    private void RefreshSelfAssemblyForBattle() => RefreshSelfAssemblyHud(team?.CurrentShip);

    private void RefreshSelfAssemblyHud(ParentShip ship)
    {
        if (team == null) return;
        if (ship != null && (run.Current?.phase is InfiniteRunPhase.Playing or InfiniteRunPhase.LevelCompleted)
            && TryGetSelfAssembly(out _, out int threshold))
            team.Effects.SetTeamProgress(PlayerEffectType.SelfAssembly, (float)ship.SelfAssemblyMetal / threshold,
                $"{ship.SelfAssemblyMetal}/{threshold}");
        else
            team.Effects.Remove(PlayerEffectType.SelfAssembly, PlayerEffectScope.Team);
    }

    private void ResetSelfAssemblyBattle()
    {
        if (team == null) return;
        team.ResetSelfAssembly();
        team.Effects.Remove(PlayerEffectType.SelfAssembly, PlayerEffectScope.Team);
    }

    public bool TryReviveTeam(PlayerController player)
    {
        if (reviving) return true; // Reentrant death callbacks must not enter terminal settlement.
        if (!IsActive || !HasTeam || team != player || !player.CanReviveRunBuffTeam || RevivalCharges <= 0) return false;
        reviving = true;
        try
        {
            // Reserve before any HP, ability, visibility or selection callback can fire.
            foreach (var progress in State.buffs)
                if (progress.remainingRevives > 0) { progress.remainingRevives--; break; }
            player.ReviveRunBuffTeam();
            Changed?.Invoke();
            return true;
        }
        finally { reviving = false; }
    }
    private void RefreshModifiers()
    {
        var state = State;
        if (ReferenceEquals(cachedState, state)) return;
        cachedState = state;
        modifiers = RunBuffModifiers.Identity;
        if (state?.buffs != null) foreach (var progress in state.buffs)
            if (Catalog.TryGet(progress.id, out var definition)) definition.Accumulate(progress, ref modifiers);
    }
    private void OnRunChanged()
    {
        cachedState = null; modifiers = RunBuffModifiers.Identity;
        if (team != null && team.HasRunBuffTeam)
        {
            team.ApplyRunBuffVitalMultipliers(1f, 1f);
            team.ApplyRunBuffShields(0f, 0f);
            team.ApplyRunBuffHulls(0f, 0f);
            team.Effects.Remove(PlayerEffectType.EvasiveReflex, PlayerEffectScope.Team);
        }
        ResetSelfAssemblyBattle();
        DetachTeam();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        run.StateChanged -= OnRunChanged;
        run.BetweenLevelsEntered -= ResetSelfAssemblyBattle;
        run.BattleStarted -= RefreshSelfAssemblyForBattle;
        DetachTeam();
    }
}
