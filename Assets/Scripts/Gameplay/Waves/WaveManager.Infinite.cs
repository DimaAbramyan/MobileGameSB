using System;
using System.Collections;
using UnityEngine;
using Zenject;

public partial class WaveManager
{
    [InjectOptional] private InfiniteRunService infinite;
    [InjectOptional] private ProjectilePoolController legacyProjectilePool;
    private bool infiniteWaveActive, infiniteAdvancing, infiniteTransitionScheduled, applicationQuitting;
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

    private bool CaptureInfiniteCheckpoint()
    {
        if (checkpoints == null || infinite?.Current == null || playerController?.CurrentShip == null) return false;
        bool saved = checkpoints.Capture(new WaveCheckpointData
        {
            mode = BattleMode.Infinite, infinite = infinite.Current.Copy(),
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
        if (infinite.ContractExpired)
        {
            FinishBattleDefeat(forceTeamDeath: true);
            yield break;
        }
        EndAnomalies();
        CleanupInfiniteLevel();
        yield return null; // OnDisable/Destroy callbacks cannot leak into the next plan.
        if (IsBattleFinished) yield break;
        infinite.EnterBetweenLevels();
        // Commit the completed plan first: recovery must not replay its final wave.
        bool captured = CaptureCheckpoint();
        if (!captured && checkpoints.PersistenceStatus != SavePersistenceStatus.PendingRetry)
        { LogWarning("Infinite is held between levels because its checkpoint cannot be saved."); yield break; }
        while (checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry)
        {
            if (IsBattleFinished) yield break;
            yield return null;
        }
        if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
        if (InfiniteLevelRewards != null && waveProgressPopup != null
            && (InfiniteLevelRewards.HasAdventurerReward || InfiniteLevelRewards.HasEvolutionReward))
        {
            infinite.Configuration.runBuffCatalog.TryGet(InfiniteLevelRewards.evolutionBuffId, out var bonusBuff);
            yield return waveProgressPopup.ShowInfiniteVictoryAndWait(InfiniteLevelRewards, bonusBuff?.DisplayName);
        }
        if (IsBattleFinished) yield break;
        while (!infinite.CanContinue)
        {
            if (IsBattleFinished) yield break;
            yield return null;
        }
        if (!infinite.TryPrepareNextLevel(out string reason))
        { LogError("Cannot prepare next Infinite level: " + reason); yield break; }
        InfiniteLevelRewards = null;
        if (!InitializeInfiniteWaves()) yield break;
        PreloadWaves();
        BeginAnomalies(null);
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
        if (checkpoints != null && !checkpoints.Abandon()
            && checkpoints.PersistenceStatus != SavePersistenceStatus.PendingRetry) return false;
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
        if (!IsInfinite || applicationQuitting || IsBattleFinished) return;
        infinite?.Finish(true);
        checkpoints?.Abandon();
    }
}
