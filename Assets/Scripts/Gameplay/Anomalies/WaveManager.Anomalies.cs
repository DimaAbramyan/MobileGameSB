using UnityEngine;

public partial class WaveManager
{
    private BattleAnomalyRuntime anomalyRuntime;
    public BattleAnomalyRuntime ActiveAnomalies => anomalyRuntime;

    private BattleAnomalyPlan ResolveAnomalyPlan(BattleAnomalySnapshot snapshot)
    {
        var plan = snapshot?.plan;
        if (plan?.HasAnomalies != true) plan = InfiniteState?.level?.anomalyPlan;
#if UNITY_EDITOR
        if (IsAnomalyTest) plan = BattleAnomalyTestLaunch.Plan;
#endif
        if (plan?.HasAnomalies != true) return null;
        if (!plan.IsValid())
        {
            LogError("Invalid battle anomaly plan.");
            return null;
        }
        return plan;
    }

    private void BeginAnomalies(BattleAnomalySnapshot snapshot)
    {
        var plan = ResolveAnomalyPlan(snapshot);
        if (plan == null || playerController == null) return;
        anomalyRuntime = new BattleAnomalyRuntime(transform, plan,
            snapshot?.plan?.HasAnomalies == true ? snapshot : null, playerController,
            projectileSpawner, playerProjectileRegistry);
    }

    private void FixedUpdate()
    {
        if (anomalyRuntime != null && !IsBattleFinished) anomalyRuntime.Tick(Time.fixedDeltaTime);
    }

    private BattleAnomalySnapshot AnomalySnapshot() => anomalyRuntime?.Simulation.Capture();

    private void EndAnomalies()
    {
        enemyManager?.ConfigureBattleAnomalies(null);
        var active = anomalyRuntime;
        anomalyRuntime = null;
        active?.Dispose();
    }

    private static bool IsAnomalyTest
    {
        get
        {
#if UNITY_EDITOR
            return BattleAnomalyTestLaunch.IsActive;
#else
            return false;
#endif
        }
    }

    private static int AnomalyTestSeed
    {
        get
        {
#if UNITY_EDITOR
            return BattleAnomalyTestLaunch.Plan?.seed ?? 0;
#else
            return 0;
#endif
        }
    }

    private bool SetAnomalyTestWave()
    {
#if UNITY_EDITOR
        if (IsAnomalyTest && BattleAnomalyTestLaunch.WavePrefab != null)
        {
            wavePrefabs.Add(BattleAnomalyTestLaunch.WavePrefab);
            waveConfigIndices.Add(0);
            return true;
        }
#endif
        return false;
    }
}
