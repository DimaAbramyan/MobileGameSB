using System;
using System.Collections;
using UnityEngine;
using Zenject;

public partial class WaveManager
{
    [InjectOptional] private InfiniteRunService infinite;
    [InjectOptional] private ProjectilePoolController legacyProjectilePool;
    private bool infiniteWaveActive, infiniteAdvancing, infiniteTransitionScheduled, applicationQuitting;
    private InfiniteMapRouteView infiniteRouteView;
    private IDisposable infiniteRouteActions;
    public bool IsInfinite => LevelLoader.SelectedMode == BattleMode.Infinite;
    public InfiniteRunState InfiniteState => IsInfinite ? infinite?.Current : null;
    public InfiniteLevelRewardReceipt InfiniteLevelRewards { get; private set; }
    private Game.Infrastructure.Analytics.GameplayAnalytics ClassicAnalytics => IsInfinite || IsAnomalyTest ? null : analytics;

    private bool InitializeInfiniteWaves()
    {
        if (infinite?.Current == null || checkpoints == null)
        { LogError("Infinite requires a prepared run and the existing checkpoint service."); return false; }
        if (!infinite.TryGetWaves(out var waves, out string reason))
        { LogError(reason); return false; }
        wavePrefabs = waves;
        waveConfigIndices.Clear();
        for (int i = 0; i < waves.Count; i++) waveConfigIndices.Add(i);
        currentWaveIndex = infinite.Current.currentWaveIndex;
        return true;
    }

    private bool CaptureInfiniteCheckpoint(InfiniteRunState routeDraft = null)
    {
        if (infinite?.IsRouteBattlePreview == true) return true;
        if (checkpoints == null || infinite?.Current == null || playerController?.CurrentShip == null) return false;
        bool saved = checkpoints.Capture(new WaveCheckpointData
        {
            mode = BattleMode.Infinite, infinite = routeDraft ?? infinite.Current.Copy(),
            runId = runId, seed = runSeed, levelId = selectedLevelConfig.Id,
            difficulty = selectedLevelConfig.Difficulty, waveIndex = infinite.Current.currentWaveIndex,
            waveName = currentWaveIndex < wavePrefabs.Count ? wavePrefabs[currentWaveIndex].name : string.Empty,
            loadouts = checkpoints.Loadouts, player = playerController.CaptureRunState(), anomalies = AnomalySnapshot(),
            points = PointsCollector.Points, maxPoints = PointsCollector.MaxPoints,
            bonuses = PointsCollector.Bonuses, maxBonuses = PointsCollector.MaxBonuses
        }, out var reward, out var settledBuffs, playerController.HasMatchingRunBuffAbility);
        if (reward != null)
        {
            InfiniteLevelRewards = reward;
            infinite.Current.levelReward = reward;
            if (settledBuffs != null && (infinite.Current.runBuffs?.GetLevel(reward.evolutionBuffId) ?? 0) < reward.evolutionBuffLevel)
            {
                if (runBuffs != null) runBuffs.ApplyRewardState(settledBuffs);
                else infinite.Current.runBuffs = settledBuffs;
            }
        }
        return saved;
    }

    private bool TryLatchInfiniteWave()
    {
        if (!infiniteWaveActive || infiniteAdvancing || infinite?.Current == null) return false;
        if (!infinite.TryCompleteWave(infinite.Current.currentLevelIndex, currentWaveIndex)) return false;
        infiniteWaveActive = false;
        infiniteAdvancing = true;
        return true;
    }

    private void AdvanceInfiniteWave()
    {
        if (!infiniteAdvancing) { CompleteCurrentWave(); return; }
        if (infiniteTransitionScheduled) return;
        infiniteTransitionScheduled = true;
        currentWaveIndex = infinite.Current.currentWaveIndex;
        if (waveRoutine != null) StopCoroutine(waveRoutine);
        waveRoutine = StartCoroutine(infinite.Current.phase == InfiniteRunPhase.LevelCompleted
            ? AdvanceInfiniteLevel() : ContinueInfiniteWave());
    }

    private IEnumerator ContinueInfiniteWave()
    {
        // Finish the originating clear callback before disposing its encounter.
        yield return null;
        if (IsBattleFinished) yield break;
        CleanupInfiniteWaveRoot();
        CaptureCheckpoint();
        yield return ActivateWaveRoutine(true);
    }

    private IEnumerator AdvanceInfiniteLevel()
    {
        infiniteAdvancing = true;
        infiniteWaveActive = false;
        infiniteTransitionScheduled = true;
        yield return null;
        if (IsBattleFinished) yield break;
        if (!infinite.IsRouteBattlePreview && infinite.ContractExpired)
        {
            FinishBattleDefeat(forceTeamDeath: true);
            yield break;
        }
        EndAnomalies();
        CleanupInfiniteLevel();
        yield return null; // OnDisable/Destroy callbacks cannot leak into the next plan.
        if (IsBattleFinished) yield break;
        bool returnedFromPreview = infinite.IsRouteBattlePreview;
        if (returnedFromPreview && !RestoreRoutePreview()) yield break;
        if (infinite.Current.phase == InfiniteRunPhase.LevelCompleted)
            playerController?.TeamBarrier.Clear(includePermanent: false);
        infinite.EnterBetweenLevels(playerController);
        // Commit the completed plan first: recovery must not replay its final wave.
        bool captured = returnedFromPreview || CaptureCheckpoint();
        if (!captured && checkpoints.PersistenceStatus != SavePersistenceStatus.PendingRetry)
        { LogWarning("Infinite is held between levels because its checkpoint cannot be saved."); yield break; }
        while (checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry)
        {
            if (IsBattleFinished) yield break;
            yield return null;
        }
        if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
        if (!returnedFromPreview && InfiniteLevelRewards != null && waveProgressPopup != null
            && (InfiniteLevelRewards.HasAdventurerReward || InfiniteLevelRewards.HasEvolutionReward))
        {
            infinite.Configuration.runBuffCatalog.TryGet(InfiniteLevelRewards.evolutionBuffId, out var bonusBuff);
            yield return waveProgressPopup.ShowInfiniteVictoryAndWait(InfiniteLevelRewards, bonusBuff?.DisplayName);
        }
        if (IsBattleFinished) yield break;
        if (infinite.Current.sector != null)
        {
            yield return WaitForInfiniteRouteSelection();
            if (IsBattleFinished || infinite.Current.phase != InfiniteRunPhase.Playing) yield break;
        }
        else
        {
            while (!infinite.CanContinue)
            {
                if (IsBattleFinished) yield break;
                yield return null;
            }
            if (!infinite.TryPrepareNextLevel(out string reason))
            { LogError("Cannot prepare next Infinite level: " + reason); yield break; }
        }
        InfiniteLevelRewards = null;
        if (!InitializeInfiniteWaves()) yield break;
        PreloadWaves();
        BeginAnomalies(null);
        infinite.BeginBattleEffects(playerController);
        captured = CaptureCheckpoint();
        if (!captured && checkpoints.PersistenceStatus != SavePersistenceStatus.PendingRetry)
        { LogWarning("Infinite next level is prepared but cannot be checkpointed."); yield break; }
        while (checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry)
        {
            if (IsBattleFinished) yield break;
            yield return null;
        }
        if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved || IsBattleFinished) yield break;
        yield return ActivateWaveRoutine(true);
    }

    private IEnumerator WaitForInfiniteRouteSelection()
    {
        if (!infinite.TryStageRouteSector(out var draft, out string reason))
        { LogError("Cannot open Infinite sector: " + reason); yield break; }
        if (draft != null)
        {
            try
            {
                if (!CaptureInfiniteCheckpoint(draft) && checkpoints.PersistenceStatus != SavePersistenceStatus.PendingRetry)
                { LogError("Cannot checkpoint the next Infinite sector."); yield break; }
                while (!IsBattleFinished && checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry)
                    yield return null;
                if (IsBattleFinished || checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
                infinite.CommitPreparedSector(draft);
            }
            finally { infinite.CancelPreparedSector(); }
        }

        playerController.CancelGameplayInput();
        infiniteRouteActions = playerController.ActionLocks.Acquire(PlayerActions.Movement | PlayerActions.ShipSwitch | PlayerActions.Ability);
        try
        {
            var config = infinite.Configuration;
            infiniteRouteView = new InfiniteMapRouteView(transform, infinite.Current.sector, config.routeStyle, config.previewOffRouteNodes);
            if (infinite.Current.sector.CurrentMerchant is { } resumedMerchant)
            {
                yield return WaitForInfiniteMerchant(resumedMerchant);
                if (resumedMerchant.state == InfiniteMapNodeState.Current) yield break;
            }
            if (infinite.Current.sector.CurrentPortal != null)
            {
                yield return WaitForInfinitePortal();
                if (infinite.Current.sector.CurrentPortal != null) yield break;
            }
            int attemptedArrival = 0;
            while (!IsBattleFinished && infinite.Current.phase == InfiniteRunPhase.BetweenLevels)
            {
                yield return null;
                if (infiniteRouteView == null) yield break;
                if (infinite.Current.activeEvent != null)
                {
                    yield return WaitForInfiniteEvent();
                    if (infiniteRouteView == null || IsBattleFinished || infinite.Current.activeEvent != null) yield break;
                    continue;
                }
                var graph = infinite.Current.sector;
                int id = infiniteRouteView.TakeSelection();
                if (graph.pendingArrival != attemptedArrival)
                {
                    attemptedArrival = graph.pendingArrival;
                    if (attemptedArrival != 0) id = attemptedArrival - 1;
                }
                if (id < 0) continue;
                if ((uint)id >= (uint)graph.nodes.Length) continue;
                var node = graph.nodes[id];
                if (graph.CanTransit(id))
                {
                    if (!TryCommitPortalRoute(WaveCheckpointService.PortalCommand.Transit, id, out var transit))
                    { infiniteRouteView.Refresh(InfinitePreparationPanel.Text("infinite.error.save"), true); continue; }
                    yield return ApplySavedPortalRoute(transit);
                    if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved || IsBattleFinished || infiniteRouteView == null) yield break;
                    infiniteRouteView.Refresh(null, true);
                    continue;
                }
                if (node.type == InfiniteMapNodeType.Portal)
                {
                    if (!TryCommitPortalRoute(WaveCheckpointService.PortalCommand.Enter, id, out var portal))
                    { infiniteRouteView.Refresh(InfinitePreparationPanel.Text("infinite.error.save"), true); continue; }
                    yield return ApplySavedPortalRoute(portal);
                    if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved || IsBattleFinished || infiniteRouteView == null) yield break;
                    attemptedArrival = 0;
                    yield return WaitForInfinitePortal();
                    if (graph.CurrentPortal != null) yield break;
                    continue;
                }
                if (node.type == InfiniteMapNodeType.Merchant)
                {
                    bool preview = node.state != InfiniteMapNodeState.Available;
                    if (preview && (!config.previewOffRouteNodes || node.state == InfiniteMapNodeState.Completed)) continue;
                    yield return WaitForInfiniteMerchant(node, preview);
                    if (!preview && node.state == InfiniteMapNodeState.Current) yield break;
                    continue;
                }
                if (config.previewOffRouteNodes && graph.routePosition == 0 && node.state != InfiniteMapNodeState.Available)
                {
                    if (node.type == InfiniteMapNodeType.Event)
                    {
                        yield return PreviewRouteEvent(node);
                        continue;
                    }
                    if (TryStartRoutePreview(node, out string error)) yield break;
                    infiniteRouteView.Refresh(error, true);
                    continue;
                }
                if (node.type == InfiniteMapNodeType.Event)
                {
                    if (!TryCommitInfiniteEvent(id, -1, -1, out string error))
                    { infiniteRouteView.Refresh(error, true); continue; }
                    yield return WaitForInfiniteEventSave();
                    if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
                    continue;
                }
                if (!infinite.TrySelectRouteNode(id, out string message))
                { infiniteRouteView.Refresh(message, true); continue; }
                if (infinite.Current.phase == InfiniteRunPhase.Playing) yield break;

                // Other route activities use the existing checkpoint path.
                infiniteRouteView.Refresh(message, false);
                if (!CaptureCheckpoint() && checkpoints.PersistenceStatus != SavePersistenceStatus.PendingRetry) yield break;
                while (!IsBattleFinished && checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry)
                    yield return null;
                if (infiniteRouteView == null || IsBattleFinished || checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
                infiniteRouteView.Refresh(message, true);
            }
        }
        finally { CloseInfiniteRoute(); }
    }

    private bool TryCommitPortalRoute(WaveCheckpointService.PortalCommand command, int target, out InfiniteMapGraph saved)
        => checkpoints.TryCommitPortal(runId, infinite.Current, command, target, out saved, out _);

    private IEnumerator ApplySavedPortalRoute(InfiniteMapGraph saved)
    {
        yield return WaitForInfiniteEventSave();
        if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved || IsBattleFinished || infiniteRouteView == null) yield break;
        var graph = infinite.Current.sector;
        for (int i = 0; i < graph.nodes.Length; i++)
            graph.nodes[i].state = saved.nodes[i].state;
        graph.ApplyNavigation(saved);
    }

    private IEnumerator WaitForInfinitePortal()
    {
        var graph = infinite.Current.sector;
        infiniteRouteView.ShowPortal();
        while (!IsBattleFinished && infiniteRouteView != null && graph.CurrentPortal != null)
        {
            yield return null;
            if (IsBattleFinished || infiniteRouteView == null) yield break;
            var action = infiniteRouteView.TakePortalAction();
            int target = infiniteRouteView.TakeSelection();
            WaveCheckpointService.PortalCommand command;
            switch (action)
            {
                case InfiniteMapRouteView.PortalAction.Activate: command = WaveCheckpointService.PortalCommand.Activate; break;
                case InfiniteMapRouteView.PortalAction.Continue: command = WaveCheckpointService.PortalCommand.Skip; break;
                case InfiniteMapRouteView.PortalAction.Cancel: command = WaveCheckpointService.PortalCommand.Cancel; break;
                case InfiniteMapRouteView.PortalAction.Confirm:
                    command = WaveCheckpointService.PortalCommand.Confirm;
                    target = graph.portalTarget - 1;
                    break;
                default:
                    if (target < 0) continue;
                    command = WaveCheckpointService.PortalCommand.Select;
                    break;
            }
            if (!TryCommitPortalRoute(command, target, out var saved))
            { infiniteRouteView.ShowPortalError(); continue; }
            yield return ApplySavedPortalRoute(saved);
            if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved || IsBattleFinished || infiniteRouteView == null) yield break;
            if (graph.CurrentPortal != null) infiniteRouteView.ShowPortal();
        }
        infiniteRouteView?.ClosePortalView();
    }

    private IEnumerator WaitForInfiniteEvent()
    {
        var catalog = infinite.Configuration.eventCatalog;
        var view = infiniteRouteView.OpenEvent(catalog.eventPrefab);
        while (!IsBattleFinished && view != null && infinite.Current.activeEvent is { } state)
        {
            var node = infinite.Current.sector.nodes[state.nodeId];
            var definition = catalog.Find(node.eventData.eventId);
            var stage = definition.FindStage(state.stageId);
            view.Show(stage, definition.title);
            while (!IsBattleFinished && view != null)
            {
                yield return null;
                if (view == null || IsBattleFinished) yield break;
                var pending = infinite.Current.shipSelection;
                int choice = pending != null && !pending.merchant ? pending.action : view.TakeSelection();
                if (choice < 0) continue;
                Func<ShipSelectionCandidate, bool> eligible = null;
                var description = (uint)choice < (uint)stage.choices.Length
                    ? stage.choices[choice].GetShipTarget(infinite.Configuration.runBuffCatalog, out eligible) : null;
                string shipId = null;
                if (description != null || pending != null)
                {
                    var intent = pending ?? new InfiniteShipSelectionIntent { nodeId = state.nodeId, revision = state.Revision, action = choice };
                    yield return SelectInfiniteShip(intent, description, eligible, id => shipId = id);
                    if (IsBattleFinished || view == null) yield break;
                    if (shipId == null)
                    {
                        yield return CancelInfiniteShipSelection();
                        if (infinite.Current.shipSelection != null) yield break;
                        view.Show(stage, definition.title);
                        continue;
                    }
                }
                if (TryCommitInfiniteEvent(state.nodeId, state.Revision, choice, out string error, shipId)) break;
                yield return CancelInfiniteShipSelection();
                if (infinite.Current.shipSelection != null) yield break;
                view.ShowUnavailable(error);
            }
            yield return WaitForInfiniteEventSave();
            if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
        }
        infiniteRouteView?.CloseEvent();
    }

    private IEnumerator WaitForInfiniteEventSave()
    {
        while (!IsBattleFinished && checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry)
            yield return null;
    }

    private bool TryCommitInfiniteEvent(int node, int revision, int choice, out string reason, string shipId = null)
    {
        bool Offer(RunBuffDefinition definition, RunBuffState state) => runBuffs != null && runBuffs.CanOffer(definition, state);
        var current = infinite.Current;
        var vitals = choice >= 0 ? playerController.CaptureRunState() : null;
        if (!checkpoints.TryCommitSelectedEvent(runId, current, node, revision, choice, vitals, Offer, shipId, out var committed, out reason))
            return false;
        // Keep the live graph instance used by the map view.
        for (int i = 0; i < current.sector.nodes.Length; i++)
        {
            current.sector.nodes[i].state = committed.infinite.sector.nodes[i].state;
            current.sector.nodes[i].eventData = committed.infinite.sector.nodes[i].eventData;
        }
        current.sector.ApplyNavigation(committed.infinite.sector);
        current.activeEvent = committed.infinite.activeEvent;
        current.shipSelection = committed.infinite.shipSelection;
        current.eventUsage = committed.infinite.eventUsage;
        current.eventUsageVersion = committed.infinite.eventUsageVersion;
        current.battleEffects = committed.infinite.battleEffects;
        if (choice >= 0)
        {
            if (runBuffs != null) runBuffs.ApplyRewardState(committed.infinite.runBuffs);
            else current.runBuffs = committed.infinite.runBuffs;
            playerController.ApplyEventVitals(committed.player);
        }
        return true;
    }

    private void CloseInfiniteRoute()
    {
        infiniteRouteView?.Dispose();
        infiniteRouteView = null;
        infiniteRouteActions?.Dispose();
        infiniteRouteActions = null;
    }

    private void CleanupInfiniteWaveRoot()
    {
        CleanupCurrentInlineSubWave();
        if (currentWaveInstance == null) return;
        StopBattleObject(currentWaveInstance);
        Destroy(currentWaveInstance);
        currentWaveInstance = null;
    }

    private void CleanupInfiniteLevel()
    {
        CloseInfiniteRoute();
        CleanupInfiniteWaveRoot();
        foreach (var wave in preloadedWaveInstances)
            if (wave != null) { StopBattleObject(wave); Destroy(wave); }
        preloadedWaveInstances.Clear();
        if (preloadedWavesRoot != null) Destroy(preloadedWavesRoot.gameObject);
        preloadedWavesRoot = null;
        if (enemyManager?.enemyList != null)
        {
            foreach (var enemy in enemyManager.enemyList.ToArray())
                if (enemy != null) { StopBattleObject(enemy.gameObject); Destroy(enemy.gameObject); }
            enemyManager.enemyList.Clear();
        }
        StopWaveClearEffects();
        projectileCollisionRegistry?.ClearForLevelTransition();
        playerProjectileRegistry?.ClearForLevelTransition();
        projectileSpawner?.ClearForLevelTransition();
        playerProjectileSpawner?.ClearForLevelTransition();
        bossProjectilePool?.ClearActiveProjectiles();
        legacyProjectilePool?.ClearActiveProjectiles();
        foreach (var projectile in FindObjectsByType<EnemyProjectile>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (projectile.gameObject.scene == gameObject.scene)
            { StopBattleObject(projectile.gameObject); projectile.DestroyForSystemCleanup(); }
        foreach (var explosion in FindObjectsByType<Explode>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (explosion.gameObject.scene == gameObject.scene)
            { StopBattleObject(explosion.gameObject); Destroy(explosion.gameObject); }
    }

    public bool AbandonInfiniteBattle()
    {
        if (!IsInfinite) return true;
        if (infinite?.IsRouteBattlePreview == true)
        {
            ReturnFromRoutePreview();
            return false;
        }
        if (checkpoints != null && !checkpoints.Abandon()
            && checkpoints.PersistenceStatus != SavePersistenceStatus.PendingRetry) return false;
        playerController?.EndGrazing();
        playerController?.TeamBarrier.Clear(includePermanent: true);
        infinite?.Finish(true);
        battleFailed = true; // Terminal latch before disabling old enemy scripts.
        EndAnomalies();
        EndBattleAudio();
        canStartWaves = false;
        if (waveRoutine != null) StopCoroutine(waveRoutine);
        waveRoutine = null;
        if (waveProgressPopup != null) waveProgressPopup.Hide();
        CleanupInfiniteLevel();
        StopEcsProjectiles();
        bossProjectilePool?.StopBattle();
        checkpoints?.EndBattle();
        return true;
    }

    private void OnApplicationQuit() { applicationQuitting = true; }
    private void FinishInfiniteSceneExit()
    {
        // App shutdown retains the boundary for recovery; voluntary scene navigation ends the run.
        if (infinite?.IsRouteBattlePreview == true)
        {
            infinite.RestoreRouteAfterPreview();
            return;
        }
        if (!IsInfinite || applicationQuitting || IsBattleFinished) return;
        infinite?.Finish(true);
        checkpoints?.Abandon();
    }
}
