using System;
using System.Collections.Generic;
using UnityEngine;

// Project-scoped facade over the current Infinite state, not an independent save/stat system.
public sealed class RunBuffManager : IDisposable
{
    private readonly InfiniteRunService run;
    private PlayerController team;
    private InfiniteRunState boundRun;
    private RunBuffState cachedState;
    private RunBuffModifiers modifiers = RunBuffModifiers.Identity;
    private bool reviving;
    private int mutationSeed;
    private bool mutationBattleActive;
    public RunBuffState MutationState { get; private set; }
    public event Action Changed;
    public RunBuffCatalog Catalog => run.Configuration.runBuffCatalog;
    public bool IsActive => LevelLoader.SelectedMode == BattleMode.Mutation ? MutationState != null
        : LevelLoader.SelectedMode == BattleMode.Infinite && run.Current != null
        && (run.Current.phase == InfiniteRunPhase.Playing || run.Current.phase == InfiniteRunPhase.LevelCompleted
            || run.Current.phase == InfiniteRunPhase.BetweenLevels);
    private RunBuffState State => !IsActive ? null
        : LevelLoader.SelectedMode == BattleMode.Mutation ? MutationState : run.Current.runBuffs;
    private bool IsBuffBattleActive => LevelLoader.SelectedMode == BattleMode.Mutation
        ? mutationBattleActive && MutationState != null
        : LevelLoader.SelectedMode == BattleMode.Infinite && run.Current?.phase == InfiniteRunPhase.Playing;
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

    // A Mutation run supplies its own save payload and uses the same catalog and stat projection.
    public bool BindMutationRun(RunBuffState state, int seed)
    {
        if (LevelLoader.SelectedMode != BattleMode.Mutation || Catalog == null || !Catalog.ValidateState(state))
            return false;
        EndMutationRun();
        MutationState = state ?? new RunBuffState();
        mutationSeed = seed;
        Changed?.Invoke();
        return true;
    }

    public void BeginMutationBattle(PlayerController player, bool restoring = false)
    {
        if (LevelLoader.SelectedMode != BattleMode.Mutation || MutationState == null) return;
        if (!restoring) MutationState.ResetBattleCounters();
        mutationBattleActive = true;
        BindTeam(player);
    }

    public void EndMutationBattle()
    {
        if (!mutationBattleActive) return;
        mutationBattleActive = false;
        ClearRetaliationEffects();
    }

    public void EndMutationRun()
    {
        if (MutationState == null) return;
        EndMutationBattle();
        MutationState = null;
        if (boundRun == null) DetachTeam();
        Changed?.Invoke();
    }

    internal void RecordDefenseLoss(ParentShip ship, bool shieldBroken, bool barrierUnitLost)
    {
        if (!IsBuffBattleActive || ship.IsDestroyed || ship.CurrentHealthPoints <= 0f || !TryGetShipSlot(ship, out int slot))
            return;
        var stats = Modifiers;
        if (shieldBroken && stats.EmergencyBarrier > 0 && (State.emergencyShieldUsed & (1 << slot)) == 0)
        {
            State.emergencyShieldUsed |= 1 << slot;
            ship.AddBarrier(ShipBarrierType.Temporary, stats.EmergencyBarrier);
        }
        if (barrierUnitLost && stats.RestoreShieldOnBarrierBreak)
            ship.SetShieldPoints(ship.MaximumShieldPoints);
        if (barrierUnitLost && stats.RetaliationFireRateBonus > 0f)
            team.Effects.ApplyOrRefresh(PlayerEffectType.Retaliation, PlayerEffectPolarity.Positive,
                PlayerEffectScope.SingleShip, ship, RetaliationRunBuff.Duration, PlayerEffectEndCondition.OwnerDied);
    }

    internal void RecordGrazingCharge(ParentShip ship)
    {
        if (!IsBuffBattleActive) return;
        int threshold = Modifiers.GrazingBarrierThreshold;
        if (threshold <= 0 || !TryGetShipSlot(ship, out int slot)) return;
        var state = State;
        ref int progress = ref (slot == 0 ? ref state.grazingBarrierFirst : ref state.grazingBarrierSecond);
        if (++progress >= threshold)
        {
            progress -= threshold;
            ship.AddBarrier(ShipBarrierType.Temporary, 1f);
        }
    }

    internal float GetRetaliationMultiplier(ParentShip ship)
    {
        if (!IsBuffBattleActive) return 1f;
        float bonus = Modifiers.RetaliationFireRateBonus;
        return bonus > 0f && team != null && team.Effects.HasEffect(PlayerEffectType.Retaliation, PlayerEffectScope.SingleShip, ship)
            ? 1f + bonus : 1f;
    }

    internal int ProjectileMetalPerDestruction => IsBuffBattleActive ? Modifiers.ProjectileMetal : 0;
    internal bool AnnihilationActive => IsBuffBattleActive && Modifiers.UpgradeAbilityProjectileDestruction;

    internal float ReserveCrystallization(ParentShip ship, float amount, float permanent)
    {
        if (!IsBuffBattleActive) return 0f;
        int limit = Modifiers.CrystallizationLimit;
        if (limit == 0 || !TryGetShipSlot(ship, out int slot)) return 0f;
        var state = State;
        ref float used = ref (slot == 0 ? ref state.crystallizedFirst : ref state.crystallizedSecond);
        float converted = Math.Min(amount, limit - used);
        if (converted <= 0f || permanent + converted == permanent) return 0f;
        used = Math.Min(limit, used + converted);
        return converted;
    }

    private bool TryGetShipSlot(ParentShip ship, out int slot)
    {
        slot = ship.RunSlot;
        return (uint)slot < 2 && team != null && team.IsTeamShip(ship);
    }

    private void ClearRetaliationEffects()
    {
        if (team == null) return;
        var effects = team.Effects.ActiveEffects;
        for (int i = effects.Count - 1; i >= 0; i--)
            if (effects[i].Type == PlayerEffectType.Retaliation)
                team.Effects.Remove(PlayerEffectType.Retaliation, PlayerEffectScope.SingleShip, effects[i].Owner);
    }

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
        run.BetweenLevelsEntered += RefreshSelfAssemblyForBattle;
        run.BattleStarted += BeginSelfAssemblyBattle;
    }
    public IReadOnlyList<RunBuffDefinition> GetAvailableBuffs() => Catalog.Definitions;
    public bool CanOffer(RunBuffDefinition definition) => CanOffer(definition, State);
    internal bool CanOffer(RunBuffDefinition definition, RunBuffState state) =>
        definition != null && definition.SupportsMode(LevelLoader.SelectedMode)
        && (!definition.RequiresTwoShips || HasTeam)
        && (!definition.RequiresLaserWeapon || HasTeam && team.HasRunBuffLaserWeapon)
        && (state?.GetLevel(definition.Id) ?? 0) < definition.MaximumLevel
        && (definition.CanOffer(null, state) || HasTeam && team.HasMatchingRunBuffAbility(definition, state));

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
            if (progress.id == definition.Id) return definition.ActiveDescription(progress, LevelLoader.SelectedMode == BattleMode.Mutation ? 0 : run.CompletedLevels);
        return definition.Description;
    }

    public IReadOnlyList<ActiveRunBuff> GetActiveBuffs()
    {
        var result = new List<ActiveRunBuff>();
        if (State?.buffs != null) foreach (var progress in State.buffs)
            if (Catalog.TryGet(progress.id, out var definition)) result.Add(new ActiveRunBuff(definition, progress.level,
                definition.ActiveDescription(progress, LevelLoader.SelectedMode == BattleMode.Mutation ? 0 : run.CompletedLevels)));
        return result.AsReadOnly();
    }
    public void BindTeam(PlayerController player)
    {
        if (team != player) DetachTeam();
        else if (team != null) team.OnCurrentShipChanged -= RefreshSelfAssemblyHud;
        team = player;
        boundRun = LevelLoader.SelectedMode == BattleMode.Infinite ? run.Current : null;
        if (team != null) team.OnCurrentShipChanged += RefreshSelfAssemblyHud;
        SynchronizeVitals();
        RefreshSelfAssemblyHud(team?.CurrentShip);
        team?.RefreshGrazingBuffs();
    }

    public void UnbindTeam(PlayerController player)
    {
        if (team == player) DetachTeam();
    }

    private void DetachTeam()
    {
        if (team != null)
        {
            ClearRetaliationEffects();
            team.OnCurrentShipChanged -= RefreshSelfAssemblyHud;
            team.Effects.Remove(PlayerEffectType.SelfAssembly, PlayerEffectScope.Team);
        }
        team = null;
        boundRun = null;
    }
    private bool HasTeam => LevelLoader.SelectedMode == BattleMode.Infinite && team != null
        && boundRun == run.Current && team.HasRunBuffTeam;

    public bool TryGrant(string id, out string reason)
        => TryGrant(id, -1, out reason);

    public ShipSelection SelectShipAndGrant(string id, ShipSelection prefab, Transform host,
        IReadOnlyList<ShipSelectionCandidate> ships, Action<ShipSelectionOutcome, bool> completed)
    {
        if (Catalog == null || !Catalog.TryGet(id, out var definition) || !CanOffer(definition))
        {
            completed(ShipSelectionOutcome.NoEligibleShip, false);
            return null;
        }
        var description = definition.ShipTargetDescription;
        if (description == null)
        {
            completed(ShipSelectionOutcome.Selected, TryGrant(id, out _));
            return null;
        }
        return ShipSelection.Show(prefab, host, ships, ShipSelection.Text("title"), description, member =>
            CanOffer(definition) && definition.CanTargetShip(member.Ship), result =>
            completed(result.Outcome, result.Outcome == ShipSelectionOutcome.Selected
                && TryGrant(id, result.Candidate.Ship.RunSlot, out _)));
    }

    private bool TryGrant(string id, int selectedSlot, out string reason)
    {
        reason = "Run Buffs require an active run.";
        if (!IsActive || reviving) return false;
        if (Catalog == null || !Catalog.Validate(out reason)) return false;
        reason = "Unknown Run Buff ID: " + id;
        if (!Catalog.TryGet(id, out var definition)) return false;
        reason = "Run Buff level limit reached.";
        if (GetLevel(id) >= definition.MaximumLevel) return false;
        reason = "No ship in the team has a compatible active ability.";
        if (!CanOffer(definition)) return false;
        bool mutation = LevelLoader.SelectedMode == BattleMode.Mutation;
        if (!Catalog.TryAdvance(definition, State, mutation ? mutationSeed : run.Current.runSeed, HasTeam,
            mutation ? 0 : run.CompletedLevels, mutation ? 0 : run.Current.currentLevelIndex, out var draft, out reason, selectedSlot)) return false;
        if (mutation)
        {
            MutationState = draft;
            if (selectedSlot >= 0) SynchronizeVitals();
            Changed?.Invoke();
            return true;
        }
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
        team?.RefreshGrazingBuffs();
        if (team != null && run.Current.phase == InfiniteRunPhase.Playing
            && oldSelfAssemblyLevel != GetLevel(SelfAssemblyRunBuff.Key)
            && TryGetSelfAssembly(out var selfAssembly, out int threshold))
        {
            team.UpdateSelfAssemblyThreshold(threshold, selfAssembly.BarrierPerTrigger);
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
        if (team == null || !IsActive || !HasTeam && LevelLoader.SelectedMode != BattleMode.Mutation) return;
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
        bool mutation = LevelLoader.SelectedMode == BattleMode.Mutation;
        var state = mutation ? MutationState : (run.Current.runBuffs ??= new RunBuffState());
        reason = "Invalid fractional metal bonus in run state.";
        if (!state.TryGetMetalRemainder(out decimal remainder)) return false;
        decimal total;
        try { total = checked(baseAmount * modifiers.MetalPickup + remainder); }
        catch (OverflowException) { reason = "Metal pickup exceeds numeric capacity."; return false; }
        decimal whole = decimal.Truncate(total);
        reason = "Metal pickup exceeds the existing wallet's integer capacity.";
        if (whole > int.MaxValue - wallet.Metal) return false;
        var currentBattle = !mutation && (run.Current.phase is InfiniteRunPhase.Playing or InfiniteRunPhase.LevelCompleted)
            ? run.Current : null;
        if (currentBattle != null && whole > long.MaxValue - currentBattle.levelMetalCollected)
        { reason = "Battle metal total exceeds numeric capacity."; return false; }

        // Commit before wallet callbacks so another pickup cannot reuse this remainder.
        state.metalBonusRemainder = (total - whole).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (currentBattle != null) currentBattle.levelMetalCollected += (int)whole;
        if (!run.IsRouteBattlePreview) wallet.Add(ResourceKind.Metal, (int)whole);
        if (whole > 0 && collector != null && !collector.IsDestroyed && team != null && team.IsTeamShip(collector)
            && ReferenceEquals(run.Current, currentBattle) && run.Current?.phase == InfiniteRunPhase.Playing
            && TryGetSelfAssembly(out var selfAssembly, out int threshold))
        {
            collector.CreditSelfAssembly((int)whole, threshold, selfAssembly.BarrierPerTrigger);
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

    private void BeginSelfAssemblyBattle()
    {
        if (team != null && TryGetSelfAssembly(out var selfAssembly, out int threshold))
            team.UpdateSelfAssemblyThreshold(threshold, selfAssembly.BarrierPerTrigger);
        RefreshSelfAssemblyForBattle();
    }

    private void RefreshSelfAssemblyForBattle()
    {
        if (!IsBuffBattleActive) ClearRetaliationEffects();
        RefreshSelfAssemblyHud(team?.CurrentShip);
    }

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

    private void ResetSelfAssemblyRun()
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
        ResetSelfAssemblyRun();
        DetachTeam();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        run.StateChanged -= OnRunChanged;
        run.BetweenLevelsEntered -= RefreshSelfAssemblyForBattle;
        run.BattleStarted -= BeginSelfAssemblyBattle;
        DetachTeam();
    }
}
