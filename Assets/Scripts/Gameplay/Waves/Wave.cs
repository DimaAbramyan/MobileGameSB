using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

[System.Serializable]
public sealed class WaveSubWaveCue
{
    [SerializeField] private GameObject subWavePrefab;
    [SerializeField, Min(0f)] private float startDelay;

    public WaveSubWaveCue()
    {
    }

    public WaveSubWaveCue(GameObject subWavePrefab, float startDelay)
    {
        this.subWavePrefab = subWavePrefab;
        this.startDelay = Mathf.Max(0f, startDelay);
    }

    public GameObject SubWavePrefab => subWavePrefab;
    public float StartDelay => Mathf.Max(0f, startDelay);
}

public class Wave : MonoBehaviour, IWaveEncounter
{
    [Inject] DiContainer container;
    [Inject] MetalPickupController metalPickupController;
    [Inject] PlayerController playerController;
    [InjectOptional] private EnemyProjectileEcsSpawner projectileSpawner;
    [SerializeField] private List<WaveSubWaveCue> scheduledSubWaves = new();
    [SerializeField] public List<GameObject> SubWavesToCreate;
    [SerializeField] private bool enableDebugLogs = true;

    private List<InfoAboutSubWave> subWavesInfo;
    private readonly List<Coroutine> activationRoutines = new();
    private readonly List<InfoAboutSubWave> pendingActivationSubWaves = new();
    private readonly List<float> pendingActivationDelays = new();
    private int subWavesLeft;
    WaveManager waveManager;
    private WaveMetalDropSettings metalDropSettings;
    private MetalPickup metalPickupPrefab;
    private WaveMetalDropPlan metalDropPlan;
    private bool isPrepared;
    private bool hasValidPreparation;
    private bool hasStarted;
    private WaveComposition composition;
    private EnemyProjectileEcsSpawner compositionProjectiles;
    private readonly Dictionary<InfoAboutSubWave, System.Action> compositionClearHandlers = new();
    private readonly HashSet<InfoAboutSubWave> clearedCompositionSources = new();
    private readonly List<Enemy> compositionEnemies = new();

    public IReadOnlyList<WaveSubWaveCue> ScheduledSubWaves =>
        TryGetComponent(out WaveComposition value) && value.enabled ? value.Schedule : scheduledSubWaves;

    public void ConfigureMetalDrops(
        WaveMetalDropSettings settings,
        MetalPickup pickupPrefab)
    {
        settings.Validate();
        metalDropSettings = settings;
        metalPickupPrefab = pickupPrefab;
    }

    public void Init(WaveManager waveManager)
    {
        Prepare(waveManager);
        Begin();
    }

    /// <summary>
    /// Creates inactive subwaves and their static runtime plans. It is safe to
    /// call while the encounter is preloaded, before the wave is visible.
    /// </summary>
    public bool Prepare(WaveManager owner)
    {
        if (isPrepared)
            return hasValidPreparation;

        isPrepared = true;
        hasValidPreparation = false;
        waveManager = owner;

        subWavesInfo = new List<InfoAboutSubWave>();
        activationRoutines.Clear();
        pendingActivationSubWaves.Clear();
        pendingActivationDelays.Clear();
        composition = GetComponent<WaveComposition>();
        if (composition != null && !composition.enabled) composition = null;
        Vector3[] translations = null;
        Camera gameplayCamera = playerController != null && playerController.GameplayCamera != null
            ? playerController.GameplayCamera : Camera.main;
        if (composition != null && !composition.TryResolve(gameplayCamera, transform.position.z, out translations, out string error, transform))
        {
            LogError("Invalid composition: " + error);
            return false;
        }
        IReadOnlyList<WaveSubWaveCue> schedule = GetEffectiveSchedule();

        if (schedule.Count == 0)
        {
            LogWarning("No subwaves configured.");
            return false;
        }

        subWavesLeft = 0;
        Log($"Initializing wave. Scheduled subwaves: {schedule.Count}");

        WaveAttackCoordinator coordinator = GetComponent<WaveAttackCoordinator>();
        DiContainer runtimeContainer = container;
        if (composition != null && projectileSpawner != null)
        {
            compositionProjectiles = projectileSpawner.CreateCompositionScope(GetInstanceID());
            runtimeContainer = container.CreateSubContainer();
            runtimeContainer.Bind<EnemyProjectileEcsSpawner>().FromInstance(compositionProjectiles);
        }
        for (int cueIndex = 0; cueIndex < schedule.Count; cueIndex++)
        {
            WaveSubWaveCue cue = schedule[cueIndex];
            GameObject prefab = cue.SubWavePrefab;
            if (prefab == null)
            {
                LogWarning("Skipped null subwave prefab.");
                continue;
            }

            Log(
                $"Instantiating subwave prefab: {prefab.name}, "
                + $"delay={cue.StartDelay:0.###}s",
                prefab);
            var randomState = Random.state;
            Transform cueParent = transform;
            if (composition != null && composition.Layout.Slots[cueIndex].HasOrientation)
            {
                var slot = composition.Layout.Slots[cueIndex];
                cueParent = new GameObject("Slot " + slot.Id).transform;
                cueParent.SetParent(transform, false);
                cueParent.position += translations[cueIndex];
                slot.ApplyOrientation(cueParent);
            }
            GameObject instance;
            try
            {
                if (composition != null) Random.InitState(composition.GetSlotSeed(cueIndex));
                instance = runtimeContainer.InstantiatePrefab(prefab, cueParent);
            }
            finally { if (composition != null) Random.state = randomState; }
            if (instance == null)
            {
                LogError($"Failed to instantiate subwave prefab: {prefab.name}", prefab);
                continue;
            }

            InfoAboutSubWave subWave = instance.GetComponent<InfoAboutSubWave>();
            if (subWave == null)
            {
                LogError(
                    $"Subwave prefab {prefab.name} has no InfoAboutSubWave component.",
                    prefab);
                Destroy(instance);
                continue;
            }

            if (composition == null) subWave.OnSubWaveCleared += WhenSubWaveCleared;
            else
            {
                if (cueParent == transform) instance.transform.position += translations[cueIndex];
                System.Action handler = () =>
                {
                    if (clearedCompositionSources.Add(subWave)) WhenSubWaveCleared();
                };
                compositionClearHandlers.Add(subWave, handler);
                subWave.OnSubWaveCleared += handler;
                subWave.OnEnemySpawned += RememberCompositionEnemy;
            }

            instance.SetActive(false);
            randomState = Random.state;
            try
            {
                if (composition != null) Random.InitState(composition.GetSlotSeed(cueIndex));
                subWave.PrepareForActivation();
            }
            finally { if (composition != null) Random.state = randomState; }
            coordinator?.Register(cueIndex, subWave, prefab);

            subWavesInfo.Add(subWave);
            subWavesLeft++;
            Log($"Registered subwave instance: {instance.name}", instance);

            pendingActivationSubWaves.Add(subWave);
            pendingActivationDelays.Add(cue.StartDelay);
        }

        GetComponent<WaveEnemyDifficultyModifier>()?.PrepareForWave(subWavesInfo);
        GetComponent<WaveBuffDropController>()?.PrepareDropAssignments(
            subWavesInfo);
        PrepareMetalDropPlan();

        if (subWavesLeft <= 0)
        {
            LogWarning("No valid subwaves were registered.");
            return false;
        }

        hasValidPreparation = true;
        return true;
    }

    /// <summary>
    /// Starts the already prepared encounter. Time-based activation remains in
    /// runtime so it begins only when this wave becomes current.
    /// </summary>
    public void Begin()
    {
        if (hasStarted)
            return;

        hasStarted = true;
        if (!isPrepared)
            Prepare(waveManager);

        if (!hasValidPreparation)
        {
            LogWarning("Wave preparation failed. Completing wave immediately.");
            waveManager?.GoToNextWave();
            Destroy(gameObject);
            return;
        }

        WaveDangerWarningController dangerWarning =
            GetComponent<WaveDangerWarningController>();

        float warningDuration = dangerWarning != null
            && dangerWarning.ShouldPlayWarning
            ? dangerWarning.WarningDuration
            : 0f;
        if (warningDuration > 0f)
        {
            Log(
                $"Playing danger warning for {warningDuration:0.###}s before subwaves start.",
                dangerWarning);
            activationRoutines.Add(StartCoroutine(dangerWarning.PlayWarning()));
        }

        GetComponent<WaveAttackCoordinator>()?.BeginCoordination(Time.time + warningDuration);

        for (int i = 0; i < pendingActivationSubWaves.Count; i++)
        {
            Coroutine routine = StartCoroutine(
                ActivateSubWaveAfterDelay(
                    pendingActivationSubWaves[i],
                    pendingActivationDelays[i] + warningDuration));
            activationRoutines.Add(routine);
        }
    }

    public void SpawnSubWave()
    {
        SpawnSubWaves();
    }
    void SpawnSubWaves()
    {
        Log($"Activating {subWavesInfo.Count} subwaves.");
        foreach (var subWave in subWavesInfo)
        {
            if (subWave == null)
            {
                LogWarning("Skipped null subwave instance during activation.");
                continue;
            }

            Log($"Activating subwave: {subWave.name}", subWave);
            subWave.ActivateSubWave();
        }
    }

    private IEnumerator ActivateSubWaveAfterDelay(
        InfoAboutSubWave subWave,
        float delay)
    {
        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        if (subWave == null)
        {
            LogWarning("Scheduled subwave disappeared before activation.");
            yield break;
        }

        Log($"Activating scheduled subwave: {subWave.name}", subWave);
        subWave.ActivateSubWave();
    }

    public void WhenSubWaveCleared()
    {
        if (subWavesLeft <= 0)
            return;
        subWavesLeft--;
        Log($"Subwave cleared. Remaining: {subWavesLeft}");
        if (subWavesLeft <= 0)
        {
            Log("Wave cleared. Moving to next wave.");
            waveManager?.CompleteCurrentWave();
            Destroy(gameObject);
        }
    }

    void OnDestroy()
    {
        GetComponent<WaveAttackCoordinator>()?.StopCoordination();
        metalDropPlan?.Dispose();

        for (int i = 0; i < activationRoutines.Count; i++)
        {
            if (activationRoutines[i] != null)
                StopCoroutine(activationRoutines[i]);
        }

        activationRoutines.Clear();
        pendingActivationSubWaves.Clear();
        pendingActivationDelays.Clear();

        if (subWavesInfo == null)
            return;

        foreach (var subWave in subWavesInfo)
        {
            if (subWave != null)
            {
                subWave.OnSubWaveCleared -= WhenSubWaveCleared;
                if (compositionClearHandlers.TryGetValue(subWave, out var handler))
                    subWave.OnSubWaveCleared -= handler;
                subWave.OnEnemySpawned -= RememberCompositionEnemy;
                if (composition != null && subWave is DirectedEnemySubWave directed)
                    directed.StopCompositionInstance();
            }
        }
        compositionClearHandlers.Clear();
        foreach (var enemy in compositionEnemies)
            if (enemy != null)
            {
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
            }
        compositionEnemies.Clear();
        compositionProjectiles?.Dispose();
    }

    private void RememberCompositionEnemy(Enemy enemy, int index, int count) => compositionEnemies.Add(enemy);

    public void StopComposition()
    {
        if (GetComponent<WaveComposition>() == null) return;
        GetComponent<WaveAttackCoordinator>()?.StopCoordination();
        StopAllCoroutines();
        if (subWavesInfo != null)
            foreach (var subWave in subWavesInfo)
                if (subWave is DirectedEnemySubWave directed) directed.StopCompositionInstance();
        compositionProjectiles?.Dispose();
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void PrepareMetalDropPlan()
    {
        metalDropPlan?.Dispose();
        metalDropPlan = new WaveMetalDropPlan(
            metalDropSettings,
            metalPickupPrefab,
            container,
            metalPickupController,
            playerController,
            this);
        metalDropPlan.Prepare(subWavesInfo);
    }

    private IReadOnlyList<WaveSubWaveCue> GetEffectiveSchedule()
    {
        if (composition != null) return composition.Schedule;
        if (scheduledSubWaves != null && scheduledSubWaves.Count > 0)
            return scheduledSubWaves;

        List<WaveSubWaveCue> legacySchedule = new();
        if (SubWavesToCreate == null)
            return legacySchedule;

        for (int i = 0; i < SubWavesToCreate.Count; i++)
        {
            if (SubWavesToCreate[i] == null)
                continue;

            legacySchedule.Add(new WaveSubWaveCue(SubWavesToCreate[i], 0f));
        }

        return legacySchedule;
    }

    private void Log(string message, UnityEngine.Object context = null)
    {
        if (!enableDebugLogs)
            return;

        Debug.Log($"[Wave] {message}", context != null ? context : this);
    }

    private void LogWarning(string message, UnityEngine.Object context = null)
    {
        if (!enableDebugLogs)
            return;

        Debug.LogWarning($"[Wave] {message}", context != null ? context : this);
    }

    private void LogError(string message, UnityEngine.Object context = null)
    {
        Debug.LogError($"[Wave] {message}", context != null ? context : this);
    }

    
}
