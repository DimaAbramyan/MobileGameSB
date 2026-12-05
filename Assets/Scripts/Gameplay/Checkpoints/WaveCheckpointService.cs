using Newtonsoft.Json.Linq;
using System;
using UnityEngine;

// Project-lifetime coordinator over SaveManager's existing runState, not a second save store.
public sealed partial class WaveCheckpointService : IDisposable
{
    [Zenject.InjectOptional] private Game.Infrastructure.Analytics.GameplayAnalytics analytics;
    [Zenject.InjectOptional] private InfiniteRunService infinite;
    public const string Mode = "wave-checkpoint";
    private readonly SaveManager saves;
    private readonly PlayerResourceWallet wallet;
    private readonly LevelCatalog levels;
    private readonly TeamSave team;
    private readonly ContentCatalogService content;
    private bool abandoning, resuming;
    private WaveCheckpointData analyticsAbandon;
    private int analyticsAbandonMetal;
    public SaveData[] Loadouts => team.AllSavesThatLoaded;
    public WaveCheckpointData PendingResume { get; private set; }
    public event Action Changed;
    public event Action RecoveryRequested;
    public void RequestRecovery() => RecoveryRequested?.Invoke();
    public event Action<SavePersistenceStatus> PersistenceStatusChanged
    { add => saves.PersistenceStatusChanged += value; remove => saves.PersistenceStatusChanged -= value; }
    public SavePersistenceStatus PersistenceStatus => saves.PersistenceStatus;
    public bool HasUnfinishedRun => saves.ReadRunState().hasActiveRun;
    public bool IsAbandonPending => abandoning && PersistenceStatus != SavePersistenceStatus.Saved;
    public bool IsResumePending => resuming;

    public WaveCheckpointService(SaveManager saves, PlayerResourceWallet wallet, LevelCatalog levels,
        TeamSave team, ContentCatalogService content)
    { this.saves = saves; this.wallet = wallet; this.levels = levels; this.team = team; this.content = content; saves.PersistenceStatusChanged += PersistenceChanged; }

    public WaveCheckpointData Read()
    {
        var run = saves.ReadRunState();
        if (!run.hasActiveRun || run.restoreInvalid || run.modeId != Mode || run.stateVersion != 1
            || run.pendingWaveLoot == null || run.pendingWaveLoot.metal < 0
            || run.pendingWaveLoot.gold < 0 || run.pendingWaveLoot.cores < 0) return null;
        try
        {
            var document = JsonSaveFile.Parse(run.payloadJson);
            foreach (var token in document.DescendantsAndSelf())
                if (token.Type == Newtonsoft.Json.Linq.JTokenType.Float)
                {
                    double value = token.Value<double>();
                    if (double.IsNaN(value) || double.IsInfinity(value) || System.Math.Abs(value) > float.MaxValue) return null;
                }
            var checkpoint = JsonUtility.FromJson<WaveCheckpointData>(run.payloadJson);
            if (checkpoint?.player != null && document["player"] is JObject player
                && player["grazingCount"] == null && player["grazingRemaining"] is JArray legacyTimers)
            {
                // Old checkpoints start fading at the next time a point would have expired.
                float firstExpiry = float.MaxValue;
                foreach (var timer in legacyTimers)
                {
                    if (timer.Type != JTokenType.Float && timer.Type != JTokenType.Integer) return null;
                    float remaining = timer.Value<float>();
                    if (!Finite(remaining) || remaining < 0f) return null;
                    if (remaining == 0f) continue;
                    checkpoint.player.grazingCount++;
                    firstExpiry = Mathf.Min(firstExpiry, remaining);
                }
                if (checkpoint.player.grazingCount > 0)
                    checkpoint.player.grazingDecayRemaining = firstExpiry;
            }
            return IsValid(checkpoint) && ValidateEquipment(checkpoint) ? checkpoint : null;
        }
        catch (ArgumentException) { return null; }
        catch (System.IO.InvalidDataException) { return null; }
        catch (Newtonsoft.Json.JsonException) { return null; }
    }

    public bool IsValid(WaveCheckpointData c)
    {
        if (c == null || c.version != 1 || string.IsNullOrWhiteSpace(c.runId)
            || !Enum.IsDefined(typeof(BattleMode), c.mode)
            || !ValidateWave(c) || c.loadouts == null || c.loadouts.Length == 0
            || c.player?.ships == null || c.player.ships.Length != c.loadouts.Length
            || c.player.activeSlot < 0 || c.player.activeSlot >= c.loadouts.Length
            || c.player.teamLevel < ParentShip.MinWeaponLevel || c.player.teamLevel > ParentShip.MaxWeaponLevel
            || c.loot == null || c.player.effects == null || c.player.effects.Count > 128
            || c.loot.metal < 0 || c.loot.gold < 0 || c.loot.cores < 0) return false;
        if (!Finite(c.player.barrierHealth) || c.player.barrierHealth < 0f
            || !Finite(c.player.barrierMaximum) || c.player.barrierMaximum < 0f) return false;
        if (!Finite(c.player.grazingCooldownFactor) || c.player.grazingCooldownFactor < 0f
            || c.player.grazingCooldownFactor > 1f || c.player.grazingCount < 0
            || !Finite(c.player.grazingDecayRemaining) || c.player.grazingDecayRemaining < 0f
            || (c.player.grazingCount == 0 && c.player.grazingDecayRemaining != 0f)) return false;
        bool hasAnomalies = c.anomalies != null && (c.anomalies.version != 0 || c.anomalies.plan?.HasAnomalies == true);
        if (hasAnomalies && !c.anomalies.IsValid()) return false;
        if (c.mode == BattleMode.Infinite)
        {
            var levelPlan = c.infinite.level.anomalyPlan;
            bool expectsAnomalies = c.infinite.phase == InfiniteRunPhase.Playing && levelPlan?.HasAnomalies == true;
            if (expectsAnomalies != hasAnomalies) return false;
            if (hasAnomalies && !levelPlan.Matches(c.anomalies.plan)) return false;
        }
        var suppression = hasAnomalies ? c.anomalies.plan.Find(BattleAnomalyKind.ShieldSuppression) : null;
        var modifiers = RunBuffModifiers.Identity;
        if (c.mode == BattleMode.Infinite && c.infinite.runBuffs?.buffs != null)
            foreach (var progress in c.infinite.runBuffs.buffs)
                if (infinite.Configuration.runBuffCatalog.TryGet(progress.id, out var definition))
                    definition.Accumulate(progress, ref modifiers);
        bool hasSelfAssembly = c.mode == BattleMode.Infinite && c.infinite.runBuffs?.GetLevel(SelfAssemblyRunBuff.Key) > 0;
        for (int i = 0; i < c.player.ships.Length; i++)
        {
            var ship = c.player.ships[i];
            if (ship == null || ship.slot != i || c.loadouts[i] == null || c.loadouts[i].WeaponData == null
                || !Finite(ship.health) || !Finite(ship.shield) || !Finite(ship.maxHealth) || !Finite(ship.maxShield)
                || ship.health < 0 || ship.shield < 0 || ship.maxHealth <= 0 || ship.maxShield < 0
                || !Finite(ship.temporaryBarrier) || ship.temporaryBarrier < 0f
                || !Finite(ship.permanentBarrier) || ship.permanentBarrier < 0f
                || !Finite(ship.extraHealth) || ship.extraHealth < 0f
                || (double)ship.temporaryBarrier + ship.extraHealth
                    + (i == c.player.activeSlot ? c.player.barrierHealth : 0f) > float.MaxValue
                || !Finite(ship.pickupInvulnerability) || ship.pickupInvulnerability < 0f
                || ship.selfAssemblyMetal < 0 || !Finite(ship.selfAssemblyHullBonus) || ship.selfAssemblyHullBonus < 0f
                || !hasSelfAssembly && (ship.selfAssemblyMetal != 0 || ship.selfAssemblyHullBonus != 0f)
                || ship.selfAssemblyHullBonus != 0f && c.infinite?.phase == InfiniteRunPhase.BetweenLevels
                  || !Finite(ship.runBuffShieldBonus) || ship.runBuffShieldBonus < 0 || ship.runBuffShieldBonus > ship.maxShield
                  || !Finite(ship.runBuffHullBonus) || ship.runBuffHullBonus < 0 || ship.runBuffHullBonus >= ship.maxHealth
                || ship.passives == null || ship.weapons == null
                || ship.ability != null && (!Finite(ship.ability.activationInterval) || ship.ability.activationInterval < 0f)) return false;
              float maximumHull = ship.maxHealth * modifiers.Hull;
              if (suppression != null) maximumHull = ParentShip.SuppressedHull(maximumHull, suppression.hullMultiplier);
              maximumHull += ship.selfAssemblyHullBonus;
              float maximumShield = suppression == null ? ship.maxShield * modifiers.Shield : 0f;
              if (!Finite(maximumHull) || !Finite(maximumShield) || ship.health > maximumHull || ship.shield > maximumShield)
                  return false;
              float expectedShieldBonus = 0f;
              float expectedHullBonus = 0f;
              if (c.mode == BattleMode.Infinite && c.infinite.runBuffs?.buffs != null)
                  foreach (var buff in c.infinite.runBuffs.buffs)
                      if (i < 2)
                      {
                          expectedShieldBonus += buff.shieldBySlot[i];
                          if (buff.hullBySlot?.Length == 2) expectedHullBonus += buff.hullBySlot[i];
                      }
              if (!Mathf.Approximately(ship.runBuffShieldBonus, expectedShieldBonus)) return false;
              if (!Mathf.Approximately(ship.runBuffHullBonus, expectedHullBonus)) return false;
        }
        foreach (var effect in c.player.effects)
            if (effect == null || !Finite(effect.remaining) || !Finite(effect.totalDuration) || effect.totalDuration < 0f
                || !Enum.IsDefined(typeof(PlayerEffectType), effect.type) || effect.type == PlayerEffectType.SelfAssembly
                || !Enum.IsDefined(typeof(PlayerEffectScope), effect.scope)
                || (effect.scope == PlayerEffectScope.SingleShip && (effect.ownerSlot < 0 || effect.ownerSlot >= c.player.ships.Length))) return false;
        var active = c.player.ships[c.player.activeSlot];
        return !active.destroyed && active.health > 0 && Finite(c.player.position.x)
            && Finite(c.player.position.y) && Finite(c.player.position.z);
    }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private bool ValidateWave(WaveCheckpointData checkpoint)
    {
        if (checkpoint.mode == BattleMode.Infinite)
            return infinite != null && infinite.ValidateSaved(checkpoint.infinite, out _)
                && checkpoint.waveIndex == checkpoint.infinite.currentWaveIndex;
        return levels != null && levels.TryGetLevel(checkpoint.levelId, checkpoint.difficulty, out var level)
            && checkpoint.waveIndex >= 0 && checkpoint.waveIndex < level.Waves.Count
            && level.Waves[checkpoint.waveIndex] != null && level.Waves[checkpoint.waveIndex].name == checkpoint.waveName;
    }

    public bool Capture(WaveCheckpointData checkpoint) => Capture(checkpoint, out _);

    internal bool Capture(WaveCheckpointData checkpoint, out InfiniteLevelRewardReceipt reward)
        => Capture(checkpoint, out reward, out _, null);

    internal bool Capture(WaveCheckpointData checkpoint, out InfiniteLevelRewardReceipt reward,
        out RunBuffState settledBuffs, Func<RunBuffDefinition, bool> hasMatchingAbility)
    {
        reward = null;
        settledBuffs = null;
        if (!IsValid(checkpoint) || PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;
        var previous = Read();
        bool sameRun = previous != null && previous.runId == checkpoint.runId && previous.mode == checkpoint.mode;
        bool infiniteMode = checkpoint.mode == BattleMode.Infinite;
        bool settleVictory = infiniteMode && checkpoint.infinite.phase == InfiniteRunPhase.BetweenLevels;
        bool sameLevel = infiniteMode && sameRun && previous.infinite.currentLevelIndex == checkpoint.infinite.currentLevelIndex;
        if (settleVictory && !sameLevel) return false;
        if (infiniteMode && sameRun && (previous.infinite.currentLevelIndex > checkpoint.infinite.currentLevelIndex
            || sameLevel && previous.infinite.HasLevelReward && !settleVictory))
            return false;
        if (settleVictory && previous.infinite.HasLevelReward)
        {
            reward = previous.infinite.levelReward;
            if (reward.HasEvolutionReward) settledBuffs = previous.infinite.runBuffs;
            // Between-battle rewards update barriers and the route without settling victory again.
            if (checkpoint.player.ships.Length != previous.player.ships.Length) return false;
            var sector = checkpoint.infinite.sector;
            bool changed = sector != null && JsonUtility.ToJson(sector) != JsonUtility.ToJson(previous.infinite.sector);
            if (sector != null) previous.infinite.sector = sector;
            var modifiers = checkpoint.infinite.pendingSectorModifiers;
            var previousModifiers = previous.infinite.pendingSectorModifiers;
            bool sameModifiers = (modifiers?.Count ?? 0) == (previousModifiers?.Count ?? 0);
            if (sameModifiers && modifiers != null)
                for (int i = 0; i < modifiers.Count && sameModifiers; i++) sameModifiers = modifiers[i].Equals(previousModifiers[i]);
            changed |= !sameModifiers;
            previous.infinite.pendingSectorModifiers = modifiers;
            if (previous.infinite.eventUsageVersion != checkpoint.infinite.eventUsageVersion)
            {
                changed = true;
                previous.infinite.eventUsageVersion = checkpoint.infinite.eventUsageVersion;
                previous.infinite.eventUsage = checkpoint.infinite.eventUsage;
            }
            if (JsonUtility.ToJson(previous.infinite.activeEvent) != JsonUtility.ToJson(checkpoint.infinite.activeEvent))
                return false; // Open/advance events via the profile transaction with their effects.
            changed |= CopyBarrierState(checkpoint.player, previous.player);
            if (!changed) return saves.Flush();

            string payload = JsonUtility.ToJson(previous);
            bool updated = saves.UpdateProfile(data => data.runState.payloadJson = payload);
            Changed?.Invoke();
            return updated;
        }
        // Detach all caller-owned data; subsequent combat must never mutate the saved boundary.
        checkpoint = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(checkpoint));
        bool creditedVictory = false;
        bool saved = saves.UpdateProfile(data =>
        {
            if (settleVictory)
            {
                // Record the receipt in the same profile transaction as its resource credits.
                var catalog = infinite.Configuration.runBuffCatalog;
                float previousCooldown = catalog.AbilityCooldownFactor(checkpoint.infinite.runBuffs);
                var receipt = InfiniteLevelRewardReceipt.Grant(checkpoint.infinite, catalog,
                    data.progression.resources, hasMatchingAbility);
                checkpoint.infinite.levelReward = receipt;
                if (receipt.HasEvolutionReward)
                    checkpoint.player.ScaleAbilityRecovery(previousCooldown, catalog.AbilityCooldownFactor(checkpoint.infinite.runBuffs));
                creditedVictory = receipt.HasAdventurerReward || receipt.baseGold > 0;
            }
            // Receipt consumption and the first recoverable run are one atomic profile write.
            if (checkpoint.mode == BattleMode.Infinite && data.infiniteEntry?.pending == true
                && data.infiniteEntry.entryId == checkpoint.infinite.entryId) data.infiniteEntry = null;
            var pending = data.runState.pendingWaveLoot;
            if (sameRun)
            {
                checkpoint.loot.metal = previous.loot.metal + pending.metal;
                checkpoint.loot.gold = previous.loot.gold + pending.gold;
                checkpoint.loot.cores = previous.loot.cores + pending.cores;
            }
            data.runState = new RunStateSaveData { hasActiveRun = true, modeId = Mode,
                stateVersion = 1, payloadJson = JsonUtility.ToJson(checkpoint) };
        });
        if (settleVictory)
        {
            reward = checkpoint.infinite.levelReward;
            if (reward?.HasEvolutionReward == true) settledBuffs = checkpoint.infinite.runBuffs;
        }
        if (creditedVictory) wallet.RefreshFromPersistence(notifyAdded: true);
        Changed?.Invoke();
        return saved;
    }

    internal bool TryCommitMerchant(string runId, InfiniteRunState live, int nodeId, bool complete, out string reason)
    {
        return TryCommitRoute(runId, live, graph =>
        {
            if ((uint)nodeId >= (uint)graph.nodes.Length || (uint)nodeId >= (uint)live.sector.nodes.Length) return false;
            var node = graph.nodes[nodeId];
            var expected = complete ? InfiniteMapNodeState.Current : InfiniteMapNodeState.Available;
            if (node.type != InfiniteMapNodeType.Merchant || node.state != expected
                || live.sector.nodes[nodeId].type != node.type || live.sector.nodes[nodeId].state != expected) return false;
            if (complete) graph.CompleteVisit();
            else graph.BeginVisit(node);
            return true;
        }, out _, out reason);
    }

    internal enum PortalCommand { Enter, Activate, Select, Cancel, Skip, Confirm, Transit }

    internal bool TryCommitPortal(string runId, InfiniteRunState live, PortalCommand command, int target,
        out InfiniteMapGraph committed, out string reason)
    {
        return TryCommitRoute(runId, live, graph =>
        {
            if (command == PortalCommand.Transit) return graph.TryTransit(target);
            if (command == PortalCommand.Enter)
            {
                if (!graph.TryGetAvailable(target, out var node) || node.type != InfiniteMapNodeType.Portal) return false;
                graph.BeginVisit(node);
                return true;
            }
            if (graph.CurrentPortal == null) return false;
            switch (command)
            {
                case PortalCommand.Activate:
                    if (graph.portalSelecting || !Array.Exists(graph.nodes, node => graph.CanTeleportTo(node.id))) return false;
                    graph.portalSelecting = true;
                    return true;
                case PortalCommand.Select:
                    if (!graph.portalSelecting || !graph.CanTeleportTo(target)) return false;
                    graph.portalTarget = target + 1;
                    return true;
                case PortalCommand.Cancel:
                    if (!graph.portalSelecting) return false;
                    graph.portalSelecting = false;
                    graph.portalTarget = 0;
                    return true;
                case PortalCommand.Skip:
                    if (graph.portalSelecting) return false;
                    graph.CompleteVisit();
                    return true;
                case PortalCommand.Confirm:
                    return graph.portalSelecting && graph.portalTarget == target + 1 && graph.TryTeleport(target);
                default: return false;
            }
        }, out committed, out reason);
    }

    private bool TryCommitRoute(string runId, InfiniteRunState live, Func<InfiniteMapGraph, bool> change,
        out InfiniteMapGraph committed, out string reason)
    {
        committed = null;
        reason = "The route checkpoint is unavailable.";
        if (live?.sector == null || live.phase != InfiniteRunPhase.BetweenLevels || live.activeEvent != null
            || PersistenceStatus != SavePersistenceStatus.Saved) return false;
        var stored = saves.ReadRunState().payloadJson;
        var checkpoint = Read();
        var run = checkpoint?.infinite;
        var graph = run?.sector;
        if (checkpoint?.mode != BattleMode.Infinite || checkpoint.runId != runId || run?.HasLevelReward != true
            || graph == null || run.currentLevelIndex != live.currentLevelIndex || graph.sectorIndex != live.sector.sectorIndex
            || graph.routePosition != live.sector.routePosition || graph.pendingArrival != live.sector.pendingArrival
            || graph.portalSelecting != live.sector.portalSelecting || graph.portalTarget != live.sector.portalTarget
            || !change(graph)) return false;
        if (live.pendingSectorModifiers != null)
            run.pendingSectorModifiers = new System.Collections.Generic.List<InfiniteSectorModifier>(live.pendingSectorModifiers);
        if (!IsValid(checkpoint)) return false;

        string payload = JsonUtility.ToJson(checkpoint);
        bool accepted = false;
        bool saved = saves.UpdateProfile(profile =>
        {
            if (!profile.runState.hasActiveRun || profile.runState.modeId != Mode || profile.runState.payloadJson != stored) return;
            profile.runState.payloadJson = payload;
            accepted = true;
        });
        if (!accepted || !saved && PersistenceStatus != SavePersistenceStatus.PendingRetry) return false;
        committed = graph;
        reason = null;
        Changed?.Invoke();
        return true;
    }

    private static bool CopyBarrierState(PlayerRunState source, PlayerRunState destination)
    {
        bool changed = destination.barrierHealth != source.barrierHealth
            || destination.barrierMaximum != source.barrierMaximum;
        destination.barrierHealth = source.barrierHealth;
        destination.barrierMaximum = source.barrierMaximum;
        for (int i = 0; i < source.ships.Length; i++)
        {
            var from = source.ships[i];
            var to = destination.ships[i];
            changed |= from.temporaryBarrier != to.temporaryBarrier || from.permanentBarrier != to.permanentBarrier
                || from.extraHealth != to.extraHealth;
            to.temporaryBarrier = from.temporaryBarrier;
            to.permanentBarrier = from.permanentBarrier;
            to.extraHealth = from.extraHealth;
        }
        return changed;
    }

    public bool TryPrepareContinue()
    {
        if (abandoning || PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;
        var checkpoint = Read();
        if (checkpoint == null) return false;
        resuming = true;
        // Roll back only loot collected in the interrupted wave, not other profile changes.
        saves.UpdateProfile(data =>
        {
            var pending = data.runState.pendingWaveLoot;
            var resources = data.progression.resources;
            resources.metal = Mathf.Max(0, resources.metal - pending.metal);
            resources.gold = Mathf.Max(0, resources.gold - pending.gold);
            resources.cores = Mathf.Max(0, resources.cores - pending.cores);
            data.runState.pendingWaveLoot = new ResourceSaveData();
        });
        wallet.RefreshFromPersistence(); // No ResourceAdded events on restoration.
        if (PersistenceStatus != SavePersistenceStatus.Saved) { Changed?.Invoke(); return false; }
        if (checkpoint.mode == BattleMode.Infinite && !infinite.TryRestore(checkpoint.infinite, out _))
        { resuming = false; MarkRestoreFailed(); return false; }
        if (checkpoint.mode == BattleMode.Infinite && checkpoint.infinite.runBuffs?.version == 1)
        {
            var catalog = infinite.Configuration.runBuffCatalog;
            checkpoint.player.ScaleAbilityRecovery(catalog.AbilityCooldownFactor(checkpoint.infinite.runBuffs, legacy: true),
                catalog.AbilityCooldownFactor(checkpoint.infinite.runBuffs));
            checkpoint.infinite.runBuffs.version = 2;
        }
        if (checkpoint.mode == BattleMode.Infinite && checkpoint.infinite.phase == InfiniteRunPhase.BetweenLevels)
        {
            // Old versions kept temporary pools for the completed battle in this boundary.
            checkpoint.player.barrierHealth = 0f;
            checkpoint.player.barrierMaximum = 0f;
            foreach (var ship in checkpoint.player.ships) ship.extraHealth = 0f;
        }
        PendingResume = checkpoint;
        team.AllSavesThatLoaded = checkpoint.loadouts;
        if (checkpoint.mode == BattleMode.Classic)
        {
            levels.TryGetLevel(checkpoint.levelId, checkpoint.difficulty, out var level);
            LevelLoader.SelectLevel(level);
        }
        Changed?.Invoke();
        return true;
    }

    private bool ValidateEquipment(WaveCheckpointData checkpoint)
    {
        if (content == null) return false;
        foreach (var loadout in checkpoint.loadouts)
        {
            if (string.IsNullOrWhiteSpace(loadout.hullContentId))
            { if (loadout.shipId < 0) return false; } // Existing legacy prefab array is validated by CreatePlayerShips.
            else if (!content.TryGetHull(loadout.hullContentId, loadout.shipId, out var hull)
                || hull.GameplayPrefab == null) return false;
            foreach (var weapon in loadout.WeaponData)
            {
                if (weapon == null) return false;
                if (string.IsNullOrWhiteSpace(weapon.contentId)) { if (weapon.ID < 0) return false; }
                else if (!content.TryGetWeapon(weapon.contentId, out var definition) || definition.Prefab == null) return false;
            }
        }
        return true;
    }

    // Existing defeat rules: collected resources already belong to the wallet; no victory reward.
    // Normal defeat and voluntary abandonment use this same settlement operation.
    public bool FinishDefeat() => SettleDefeat(false);
    public bool Abandon() => SettleDefeat(true);
    private bool SettleDefeat(bool voluntary)
    {
        if (resuming || PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;
        if (Read()?.mode == BattleMode.Infinite) infinite?.Finish(voluntary);
        if (voluntary && !abandoning && saves.ReadRunState().hasActiveRun)
        {
            analyticsAbandon = Read();
            analyticsAbandonMetal = saves.ReadRunState().pendingWaveLoot.metal;
        }
        saves.TrackWaveLoot = false;
        abandoning = true;
        saves.UpdateRunState(run => { run.hasActiveRun = false; run.payloadJson = string.Empty;
            run.pendingWaveLoot = new ResourceSaveData(); }, true);
        if (PersistenceStatus == SavePersistenceStatus.Saved) abandoning = false;
        PersistenceChanged(PersistenceStatus);
        Changed?.Invoke();
        return PersistenceStatus == SavePersistenceStatus.Saved;
    }

    private void PersistenceChanged(SavePersistenceStatus status)
    {
        if (status != SavePersistenceStatus.Saved || analyticsAbandon == null) return;
        var checkpoint = analyticsAbandon; analyticsAbandon = null;
        if (checkpoint.mode == BattleMode.Classic) analytics?.CheckpointAbandoned(checkpoint, analyticsAbandonMetal);
    }
    public void Dispose() { saves.PersistenceStatusChanged -= PersistenceChanged; analyticsAbandon = null; }

    public void MarkRestoreFailed()
    {
        saves.UpdateRunState(run => run.restoreInvalid = true, true);
        Changed?.Invoke();
    }

    // Explicit replay ends the old run without restoring it or granting victory rewards.
    public bool TryPrepareRestart()
    {
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;
        EndBattle();
        return FinishDefeat() || PersistenceStatus == SavePersistenceStatus.PendingRetry;
    }

    public void BeginBattle() { resuming = false; abandoning = false; saves.TrackWaveLoot = true; }
    public void EndBattle() { saves.TrackWaveLoot = false; PendingResume = null; resuming = false; }
}
