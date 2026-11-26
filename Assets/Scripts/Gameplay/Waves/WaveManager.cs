using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zenject;


public partial class WaveManager : MonoBehaviour
{
    [Zenject.InjectOptional] private Game.Infrastructure.Analytics.GameplayAnalytics analytics;
    [Inject] DiContainer container;
    [InjectOptional] private WaveCheckpointService checkpoints;
    [InjectOptional] private RunBuffManager runBuffs;
    private string runId;
    private int runSeed;
    [Inject] LevelCatalog levelCatalog;
    [Inject] private PlayerController playerController;
    [Inject] private EnemyManager enemyManager;
    [Inject] private EnemyProjectileCollisionRegistry projectileCollisionRegistry;
    [InjectOptional] private EnemyProjectileEcsSpawner projectileSpawner;
    [InjectOptional] private BossProjectilePool bossProjectilePool;
    [InjectOptional] private PlayerProjectileEcsSpawner playerProjectileSpawner;
    [InjectOptional] private PlayerProjectileCollisionRegistry playerProjectileRegistry;
    [Inject] private LevelProgressService levelProgressService;
    [Inject] private PlayerResourceWallet resourceWallet;
    [SerializeField] private Pause battlePause;
    [InjectOptional] private AudioVolumeService audioService;
    public Pause BattlePause => battlePause;
    [SerializeField] private GameObject GameOver;
    [SerializeField] private GameObject EndGame;
    [SerializeField] private WaveProgressPopup waveProgressPopup;
    [SerializeField] private bool enableDebugLogs = true;
    [Header("Wave Clear Projectile Explosion")]
    [SerializeField, Range(0.01f, 1f)] private float waveClearTimeScale = 0.3f;
    [SerializeField, Min(0f), Tooltip("Real seconds, excluding pause.")]
    private float waveClearSlowMotionDuration = 0.8f;
    [SerializeField, Min(0f), Tooltip("Radius growth in world units per real second, excluding pause.")]
    private float waveClearExplosionExpansionSpeed = 2f;
    [SerializeField, Min(0f), Tooltip("Real seconds, excluding pause. No visuals are spawned yet.")]
    private float waveClearExplosionLifetime = 7f;
    private readonly List<ProjectileClearExplosion> projectileClearExplosions = new();
    private readonly List<Collider2D> explosionHits = new(64);
    private int nextExplosionId;
    private int waveStartKillCount;
    private bool waveClearEffectStarted;
    private float slowMotionRemaining;
    private float previousTimeScale = 1f;
    private float appliedSlowTimeScale;
    private struct ProjectileClearExplosion
    {
        public int Id;
        public Vector2 Center;
        public float Age;
        public float Radius;
    }
    public event Action OnWaveCleared;
    private List<GameObject> wavePrefabs;
    private List<int> waveConfigIndices;
    private readonly List<GameObject> preloadedWaveInstances = new();
    private Transform preloadedWavesRoot;
    private LevelConfig selectedLevelConfig;
    private GameObject currentWaveInstance;
    private InfoAboutSubWave currentInlineSubWave;
    private int currentWaveIndex = 0;
    private Coroutine waveRoutine;
    private bool canStartWaves;
    private bool battleFailed;
    private bool battleCompleted;
    public bool IsBattleFinished => battleFailed || battleCompleted;
    public LevelCompletionResult CompletionResult { get; private set; }

    private WaveProgressPopup WaveProgressPopup =>
        waveProgressPopup ??= WaveProgressPopup.FindScenePopup();

    private void Awake()
    {
        audioService?.BeginBattlePlayback();
        Time.timeScale = 1f;
        wavePrefabs = new List<GameObject>();

        selectedLevelConfig = LevelLoader.GetSelectedLevel(levelCatalog);
        if (selectedLevelConfig == null)
        {
            LogError("Selected LevelConfig is null. Waves cannot be loaded.");
            return;
        }

        Log(
            $"Selected level: id={selectedLevelConfig.Id}, name={selectedLevelConfig.name}, configured waves={selectedLevelConfig.Waves?.Count ?? 0}");

        waveConfigIndices = new List<int>();
        if (IsAnomalyTest)
        {
            if (!SetAnomalyTestWave()) { LogError("Anomaly test wave is missing."); return; }
        }
        else if (IsInfinite)
        {
            if (!InitializeInfiniteWaves()) return;
        }
        else for (int configIndex = 0;
             configIndex < selectedLevelConfig.Waves.Count;
             configIndex++)
        {
            GameObject prefab = selectedLevelConfig.Waves[configIndex];
            if (prefab == null)
            {
                LogWarning("Skipped null wave prefab in LevelConfig.Waves.");
                continue;
            }

            Log($"Registered wave prefab: {prefab.name}", prefab);
            wavePrefabs.Add(prefab);
            waveConfigIndices.Add(configIndex);
        }

        if (wavePrefabs.Count == 0)
        {
            Debug.LogError(
                $"No waves configured for level {selectedLevelConfig.Id} ({selectedLevelConfig.name}).",
                selectedLevelConfig);
            return;
        }

        var resume = checkpoints?.PendingResume;
        runId = resume != null ? resume.runId : Guid.NewGuid().ToString("N");
        runSeed = IsAnomalyTest ? AnomalyTestSeed : IsInfinite ? infinite.Current.runSeed : resume != null ? resume.seed : Guid.NewGuid().GetHashCode();
        if (resume != null) currentWaveIndex = IsInfinite ? resume.waveIndex : waveConfigIndices.IndexOf(resume.waveIndex);
        canStartWaves = currentWaveIndex >= 0;
        PreloadWaves();
    }
    void Start()
    {
        if (IsBattleFinished) return;
        audioService?.BeginBattlePlayback();

        if (!canStartWaves || waveRoutine != null)
            return;

        waveRoutine = StartCoroutine(BeginBattle());
    }
    private IEnumerator BeginBattle()
    {
        // Ship, weapon and ability Start methods must finish before applying the boundary state.
        yield return null;
        if (IsBattleFinished) yield break;
        var resume = checkpoints?.PendingResume;
        if (checkpoints != null && checkpoints.HasUnfinishedRun && resume == null)
        {
            canStartWaves = false;
            LevelLoader.RequestMapOnMainMenuLoad();
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(LevelLoader.MainMenuSceneName);
            yield break;
        }
        playerController?.BeginGrazing(!IsAnomalyTest && LevelLoader.SelectedMode == BattleMode.Classic);
        if (!IsAnomalyTest) checkpoints?.BeginBattle();
        if (!IsInfinite || infinite.Current.phase == InfiniteRunPhase.Playing) BeginAnomalies(resume?.anomalies);
        if (resume != null)
        {
            bool restored = false;
            try { restored = playerController != null && playerController.RestoreRunState(resume.player); }
            catch (Exception error) { Debug.LogWarning("Cannot restore wave checkpoint: " + error.Message); }
            if (!restored)
            {
                canStartWaves = false;
                ClassicAnalytics?.CheckpointRestored(resume, false);
                checkpoints.MarkRestoreFailed();
                checkpoints.EndBattle();
                LevelLoader.RequestMapOnMainMenuLoad();
                Time.timeScale = 1f;
                UnityEngine.SceneManagement.SceneManager.LoadScene(LevelLoader.MainMenuSceneName);
                yield break;
            }
            PointsCollector.Points = resume.points; PointsCollector.MaxPoints = resume.maxPoints;
            PointsCollector.Bonuses = resume.bonuses; PointsCollector.MaxBonuses = resume.maxBonuses;
        }
        if (IsInfinite)
        {
            runBuffs?.BindTeam(playerController);
            if (infinite.ContractExpired)
            {
                FinishBattleDefeat(forceTeamDeath: true);
                yield break;
            }
        }
        ClassicAnalytics?.BeginRun(runId, selectedLevelConfig, checkpoints?.Loadouts, resume);
        if (resume != null) ClassicAnalytics?.CheckpointRestored(resume, true);
        bool boundarySaved = CaptureCheckpoint();
        if (IsInfinite && !boundarySaved)
        {
            while (checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry)
            { if (IsBattleFinished) yield break; yield return null; }
            if (checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
        }
        if (IsInfinite && infinite.Current.phase != InfiniteRunPhase.Playing)
        {
            waveRoutine = StartCoroutine(AdvanceInfiniteLevel());
            yield break;
        }
        yield return ActivateWaveRoutine(showPopupBeforeWave: true);
    }

    private bool CaptureCheckpoint()
    {
        if (IsAnomalyTest) return false;
        if (IsInfinite) return CaptureInfiniteCheckpoint();
        if (checkpoints == null || playerController == null || playerController.CurrentShip == null
            || currentWaveIndex < 0 || currentWaveIndex >= wavePrefabs.Count) return false;
        return checkpoints.Capture(new WaveCheckpointData { analytics = ClassicAnalytics?.Capture(), runId = runId, seed = runSeed,
            levelId = selectedLevelConfig.Id, difficulty = selectedLevelConfig.Difficulty,
            waveIndex = waveConfigIndices[currentWaveIndex], waveName = wavePrefabs[currentWaveIndex].name,
            loadouts = checkpoints.Loadouts, player = playerController.CaptureRunState(), anomalies = AnomalySnapshot(),
            points = PointsCollector.Points, maxPoints = PointsCollector.MaxPoints,
            bonuses = PointsCollector.Bonuses, maxBonuses = PointsCollector.MaxBonuses });
    }
    private int WaveSeed(int index) => IsInfinite ? infinite.Current.level.waves[index].seed : unchecked(runSeed * 397 ^ waveConfigIndices[index]);

    public void CompleteCurrentWave()
    {
        if (IsBattleFinished)
            return;
        if (IsInfinite && !TryLatchInfiniteWave()) return;
        if (IsInfinite && infinite.ContractExpired)
        {
            FinishBattleDefeat(forceTeamDeath: true);
            return;
        }
        ClassicAnalytics?.FinishWave(true);
        TryStartWaveClearExplosion();
        playerController?.ReviveDefeatedShips();
        OnWaveCleared?.Invoke();
        GoToNextWave();
    }

    public void GoToNextWave()
    {
        if (IsBattleFinished) return;
        if (IsInfinite) { AdvanceInfiniteWave(); return; }
        currentWaveIndex++;
        CaptureCheckpoint();
        Log($"GoToNextWave called. Next index={currentWaveIndex}, total={wavePrefabs?.Count ?? 0}");

        if (waveRoutine != null)
            StopCoroutine(waveRoutine);

        waveRoutine = StartCoroutine(ActivateWaveRoutine(showPopupBeforeWave: true));
    }

    private IEnumerator ActivateWaveRoutine(bool showPopupBeforeWave)
    {
        if (IsBattleFinished) yield break;
        if (currentWaveIndex < wavePrefabs.Count)
        {
            Log(
                $"Preparing wave {currentWaveIndex + 1}/{wavePrefabs.Count}: {wavePrefabs[currentWaveIndex]?.name}");

            if (showPopupBeforeWave && WaveProgressPopup != null)
            {
                while (slowMotionRemaining > 0f || Time.timeScale <= 0f)
                {
                    if (IsBattleFinished) yield break;
                    yield return null;
                }
                if (IsBattleFinished) yield break;

                yield return WaveProgressPopup.ShowAndWait(
                    currentWaveIndex + 1,
                    wavePrefabs.Count);
            }

            if (IsBattleFinished) yield break;
            Activate();
        }
        else
        {
            Log("All waves completed. Returning to map/end screen.");
            ReturnToMap();
        }
    }
    private void Activate()
    {
        if (IsBattleFinished) return;
        if (IsInfinite) { infiniteWaveActive = true; infiniteAdvancing = false; infiniteTransitionScheduled = false; }
        UnityEngine.Random.InitState(WaveSeed(currentWaveIndex));
        CaptureCheckpoint();
        waveStartKillCount = enemyManager != null ? enemyManager.EnemyKillCount : 0;
        waveClearEffectStarted = false;
        CleanupCurrentInlineSubWave();

        GameObject prefab = wavePrefabs[currentWaveIndex];
        if (prefab == null)
        {
            LogError($"Wave prefab at index {currentWaveIndex} is null. Skipping.");
            GoToNextWave();
            return;
        }

        bool wasPreloaded = TryTakePreloadedWave(
            currentWaveIndex,
            out currentWaveInstance);
        if (!wasPreloaded)
        {
            Log($"Instantiating wave prefab: {prefab.name}", prefab);
            currentWaveInstance = container.InstantiatePrefab(prefab, transform);
        }
        else
        {
            Log($"Activating preloaded wave prefab: {prefab.name}", prefab);
        }

        if (currentWaveInstance == null)
        {
            LogError($"Failed to instantiate wave prefab: {prefab.name}", prefab);
            GoToNextWave();
            return;
        }

        if (!wasPreloaded)
            ConfigureWaveInstance(currentWaveInstance, currentWaveIndex);

        ClassicAnalytics?.BeginWave(waveConfigIndices[currentWaveIndex], prefab.name);
        IWaveEncounter encounter =
            currentWaveInstance.GetComponent<IWaveEncounter>();
        if (encounter != null)
        {
            if (wasPreloaded && encounter is Wave preparedWave)
                preparedWave.Begin();
            else
                encounter.Init(this);
            Log(
                $"Activated {encounter.GetType().Name}: "
                + currentWaveInstance.name,
                currentWaveInstance);
            return;
        }

        currentInlineSubWave =
            currentWaveInstance.GetComponent<InfoAboutSubWave>();
        if (currentInlineSubWave != null)
        {
            currentInlineSubWave.OnSubWaveCleared += WhenInlineSubWaveCleared;
            currentInlineSubWave.ActivateSubWave();
            Log(
                $"Activated inline subwave as wave: {currentWaveInstance.name}",
                currentWaveInstance);
            return;
        }

        Debug.LogError(
            $"Wave prefab {prefab.name} has no IWaveEncounter or "
            + "InfoAboutSubWave component.",
            prefab);
        Destroy(currentWaveInstance);
        currentWaveInstance = null;
        GoToNextWave();
    }

    private void WhenInlineSubWaveCleared()
    {
        if (IsBattleFinished) return;
        Log($"Inline subwave cleared: {currentWaveInstance?.name}");
        CleanupCurrentInlineSubWave();

        if (currentWaveInstance != null)
            Destroy(currentWaveInstance);

        currentWaveInstance = null;
        CompleteCurrentWave();
    }

    private void CleanupCurrentInlineSubWave()
    {
        if (currentInlineSubWave == null)
            return;

        Log($"Cleaning inline subwave subscription: {currentInlineSubWave.name}", currentInlineSubWave);
        currentInlineSubWave.OnSubWaveCleared -= WhenInlineSubWaveCleared;
        currentInlineSubWave = null;
    }

    private void ConfigureMetalDrops(GameObject waveInstance, int waveIndex)
    {
        if (selectedLevelConfig == null
            || waveConfigIndices == null
            || waveInstance == null
            || waveIndex < 0
            || waveIndex >= waveConfigIndices.Count)
        {
            return;
        }

        WaveMetalDropSettings settings =
            selectedLevelConfig.GetWaveMetalDropSettings(
                waveConfigIndices[waveIndex]);
        Wave wave = waveInstance.GetComponent<Wave>();
        if (wave != null)
        {
            wave.ConfigureMetalDrops(
                settings,
                selectedLevelConfig.MetalPickupPrefab);
            return;
        }

        if (settings.IsEnabled)
        {
            LogWarning(
                $"Metal drop is configured for {waveInstance.name}, but it has no {nameof(Wave)} component.",
                waveInstance);
        }
    }

    private void ConfigureEnemyDifficulty(GameObject waveInstance)
    {
        if (selectedLevelConfig == null || waveInstance == null)
            return;

        WaveEnemyDifficultyModifier modifier =
            waveInstance.GetComponent<WaveEnemyDifficultyModifier>();
        modifier?.ConfigureLevelMultipliers(selectedLevelConfig);
    }

    private void PreloadWaves()
    {
        preloadedWaveInstances.Clear();
        StopWaveClearEffects();
        GameObject root = new GameObject("[Preloaded Waves]");
        preloadedWavesRoot = root.transform;
        preloadedWavesRoot.SetParent(transform, false);
        root.SetActive(false);

        for (int waveIndex = 0; waveIndex < wavePrefabs.Count; waveIndex++)
        {
            GameObject prefab = wavePrefabs[waveIndex];
            if (waveIndex < currentWaveIndex || !CanPreload(prefab))
            {
                preloadedWaveInstances.Add(null);
                continue;
            }

            var previousRandom = UnityEngine.Random.state;
            UnityEngine.Random.InitState(WaveSeed(waveIndex));
            GameObject instance;
            try { instance = container.InstantiatePrefab(prefab, preloadedWavesRoot); }
            finally { UnityEngine.Random.state = previousRandom; }
            if (instance == null)
            {
                LogWarning(
                    $"Could not preload wave prefab: {prefab.name}. It will be instantiated when needed.",
                    prefab);
                preloadedWaveInstances.Add(null);
                continue;
            }

            previousRandom = UnityEngine.Random.state;
            UnityEngine.Random.InitState(WaveSeed(waveIndex));
            try
            {
                ConfigureWaveInstance(instance, waveIndex);
                Wave wave = instance.GetComponent<Wave>();
                if (wave != null) wave.Prepare(this);
                else instance.GetComponent<InfoAboutSubWave>()?.PrepareForActivation();
            }
            finally { UnityEngine.Random.state = previousRandom; }

            preloadedWaveInstances.Add(instance);
        }
    }

    private static bool CanPreload(GameObject prefab)
    {
        return prefab != null
            && (prefab.GetComponent<Wave>() != null
                || prefab.GetComponent<InfoAboutSubWave>() != null);
    }

    private bool TryTakePreloadedWave(
        int waveIndex,
        out GameObject instance)
    {
        instance = null;
        if (waveIndex < 0 || waveIndex >= preloadedWaveInstances.Count)
            return false;

        instance = preloadedWaveInstances[waveIndex];
        if (instance == null)
            return false;

        preloadedWaveInstances[waveIndex] = null;
        instance.transform.SetParent(transform, false);
        return true;
    }

    private void ConfigureWaveInstance(GameObject waveInstance, int waveIndex)
    {
        if (IsInfinite) { infinite.ConfigureWave(waveInstance, waveIndex); return; }
        if (IsAnomalyTest) return;
        ConfigureMetalDrops(waveInstance, waveIndex);
        ConfigureEnemyDifficulty(waveInstance);
    }
    void ReturnToMap()
    {
        if (IsBattleFinished) return;
        if (IsInfinite) { AdvanceInfiniteWave(); return; }
        battleCompleted = true;
        playerController?.EndGrazing();
        EndAnomalies();
        EndBattleAudio();
        if (IsAnomalyTest)
        {
            StopEcsProjectiles();
            Debug.Log("Anomaly test wave cleared. Restart from Tools > Battle Anomalies, or exit Play Mode.");
            return;
        }
        ClassicAnalytics?.FinishRun(Game.Infrastructure.Analytics.BattleAnalyticsOutcome.Victory);
        checkpoints?.EndBattle();
        StopEcsProjectiles();
        // Store before applying rewards: callbacks and recreated UI must share this result.
        CompletionResult = new LevelCompletionResult(selectedLevelConfig, LevelLoader.LevelIndex,
            levelProgressService, resourceWallet, runId);
        CompletionResult.Commit();
        EndGame.SetActive(true);
    }
    public void MainHeroIsDead()
    {
        if (IsBattleFinished) return;
        if (IsInfinite && runBuffs != null && playerController != null)
        {
            // Ignore stale/reentrant team-death notifications after a successful revival.
            if (playerController.HasRunBuffTeam && !playerController.CanReviveRunBuffTeam) return;
            if (runBuffs.TryReviveTeam(playerController)) return;
        }
        FinishBattleDefeat();
    }

    private void FinishBattleDefeat(bool forceTeamDeath = false)
    {
        if (IsBattleFinished) return;
        // Latch before cancellation: OnDisable/event callbacks may try to advance the wave.
        battleFailed = true;
        playerController?.EndGrazing();
        if (forceTeamDeath) playerController?.ForceRunBuffDefeat();
        EndAnomalies();
        EndBattleAudio();
        if (IsInfinite) infinite?.Finish(false);
        ClassicAnalytics?.FinishRun(Game.Infrastructure.Analytics.BattleAnalyticsOutcome.Defeat);
        if (!IsAnomalyTest)
        {
            checkpoints?.FinishDefeat();
            checkpoints?.EndBattle();
        }
        canStartWaves = false;
        if (waveRoutine != null) StopCoroutine(waveRoutine);
        waveRoutine = null;
        CleanupCurrentInlineSubWave();
        if (waveProgressPopup != null) waveProgressPopup.Hide();
        StopWaveClearEffects();
        StopEcsProjectiles();
        bossProjectilePool?.StopBattle();
        if (currentWaveInstance != null) StopBattleObject(currentWaveInstance);
        foreach (var wave in preloadedWaveInstances) if (wave != null) StopBattleObject(wave);
        // Enemies can be detached from their subwave hierarchy by existing movement code.
        if (enemyManager?.enemyList != null)
            foreach (var enemy in enemyManager.enemyList.ToArray())
                if (enemy != null) StopBattleObject(enemy.gameObject);
        // One terminal cleanup of legacy scene projectiles; no per-frame scene search.
        foreach (var projectile in FindObjectsByType<EnemyProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (projectile.gameObject.scene == gameObject.scene)
            { StopBattleObject(projectile.gameObject); projectile.DestroyForSystemCleanup(); }
        if (GameOver != null) GameOver.SetActive(true);
    }

    private void StopEcsProjectiles()
    {
        // Stop event consumers before structural cleanup can invalidate captured buffers.
        projectileCollisionRegistry?.StopBattle();
        playerProjectileRegistry?.StopBattle();
        projectileSpawner?.StopBattle();
        playerProjectileSpawner?.Dispose();
    }

    private static void StopBattleObject(GameObject target)
    {
        foreach (var behaviour in target.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null) continue;
            behaviour.CancelInvoke();
            behaviour.StopAllCoroutines();
        }
        target.SetActive(false);
    }

    private void TryStartWaveClearExplosion()
    {
        if (waveClearEffectStarted || enemyManager == null
            || enemyManager.EnemyKillCount <= waveStartKillCount) return;
        waveClearEffectStarted = true;
        Vector2 center = enemyManager.LastKilledEnemyPosition;
        if (waveClearExplosionLifetime > 0f)
        {
            projectileClearExplosions.Add(new ProjectileClearExplosion
            {
                Id = ++nextExplosionId,
                Center = center
            });
        }
        if (waveClearSlowMotionDuration <= 0f || Time.timeScale <= 0f) return;
        if (slowMotionRemaining <= 0f) previousTimeScale = Time.timeScale;
        slowMotionRemaining = waveClearSlowMotionDuration;
        appliedSlowTimeScale = Mathf.Min(previousTimeScale, Mathf.Clamp(waveClearTimeScale, 0.01f, 1f));
        Time.timeScale = appliedSlowTimeScale;
    }

    private void Update()
    {
        if (battleFailed) return;
        TickWaveClearEffects(Time.unscaledDeltaTime);
    }

    private void TickWaveClearEffects(float deltaTime)
    {
        if (Time.timeScale <= 0f || deltaTime <= 0f) return;
        if (slowMotionRemaining > 0f)
        {
            // Resume after PauseOff restores the explosion's remaining slowdown.
            Time.timeScale = appliedSlowTimeScale;
            slowMotionRemaining = Mathf.Max(0f, slowMotionRemaining - deltaTime);
            if (slowMotionRemaining <= 0f) RestoreWaveClearTimeScale();
        }
        for (int i = projectileClearExplosions.Count - 1; i >= 0; i--)
        {
            ProjectileClearExplosion explosion = projectileClearExplosions[i];
            explosion.Age = Mathf.Min(waveClearExplosionLifetime, explosion.Age + deltaTime);
            explosion.Radius = explosion.Age * Mathf.Max(0f, waveClearExplosionExpansionSpeed);
            ClearLegacyProjectiles(explosion.Center, explosion.Radius);
            projectileCollisionRegistry?.SetWaveClearPurgeField(explosion.Id, new EnemyProjectilePurgeField
            {
                Center = new Unity.Mathematics.float2(explosion.Center.x, explosion.Center.y),
                Radius = explosion.Radius,
                SystemCleanup = 1,
                DestructionPolicy = EnemyProjectileDestructionPolicy.NormalAndFragile
            });
            if (explosion.Age >= waveClearExplosionLifetime)
            {
                projectileCollisionRegistry?.ClearEnemyProjectiles(explosion.Center, explosion.Radius, systemCleanup: true);
                projectileCollisionRegistry?.RemoveWaveClearPurgeField(explosion.Id);
                projectileClearExplosions.RemoveAt(i);
            }
            else projectileClearExplosions[i] = explosion;
        }
    }

    private void ClearLegacyProjectiles(Vector2 center, float radius)
    {
        if (radius <= 0f) return;
        var filter = new ContactFilter2D { useTriggers = true };
        explosionHits.Clear();
        Physics2D.OverlapCircle(center, radius, filter, explosionHits);
        float radiusSquared = radius * radius;
        for (int i = 0; i < explosionHits.Count; i++)
        {
            EnemyProjectile projectile = explosionHits[i].GetComponentInParent<EnemyProjectile>();
            if (projectile != null
                && ((Vector2)projectile.transform.position - center).sqrMagnitude <= radiusSquared)
                projectile.DestroyForSystemCleanup();
        }
    }

    private void RestoreWaveClearTimeScale()
    {
        if (Time.timeScale > 0f && Mathf.Approximately(Time.timeScale, appliedSlowTimeScale))
            Time.timeScale = previousTimeScale;
    }

    private void StopWaveClearEffects()
    {
        if (slowMotionRemaining > 0f) RestoreWaveClearTimeScale();
        slowMotionRemaining = 0f;
        for (int i = 0; i < projectileClearExplosions.Count; i++)
            projectileCollisionRegistry?.RemoveWaveClearPurgeField(projectileClearExplosions[i].Id);
        projectileClearExplosions.Clear();
    }

    private void EndBattleAudio()
    {
        audioService?.EndBattlePlayback();
        battlePause?.DismissForBattleEnd();
    }

    private void OnDisable() { EndBattleAudio(); ClassicAnalytics?.EndObservation(); checkpoints?.EndBattle(); StopWaveClearEffects(); }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        for (int i = 0; i < projectileClearExplosions.Count; i++)
            Gizmos.DrawWireSphere(projectileClearExplosions[i].Center, projectileClearExplosions[i].Radius);
    }

    private void Log(string message, UnityEngine.Object context = null)
    {
        if (!enableDebugLogs)
            return;

        Debug.Log($"[WaveManager] {message}", context != null ? context : this);
    }

    private void LogWarning(string message, UnityEngine.Object context = null)
    {
        if (!enableDebugLogs)
            return;

        Debug.LogWarning($"[WaveManager] {message}", context != null ? context : this);
    }

    private void LogError(string message, UnityEngine.Object context = null)
    {
        Debug.LogError($"[WaveManager] {message}", context != null ? context : this);
    }

    private void OnDestroy()
    {
        EndAnomalies();
        FinishInfiniteSceneExit();
        runBuffs?.UnbindTeam(playerController);
        if (waveRoutine != null)
            StopCoroutine(waveRoutine);

        CleanupCurrentInlineSubWave();
        preloadedWaveInstances.Clear();
        StopWaveClearEffects();
    }
}
