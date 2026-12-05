using System.Collections.Generic;
using UnityEngine;
using Zenject;

[DisallowMultipleComponent]
[RequireComponent(typeof(Wave))]
public sealed class WaveBuffDropController : MonoBehaviour
{
    [InjectOptional] private PlayerController playerController;
    [InjectOptional] private EnemyManager enemyManager;

    [Header("Buff Count")]
    [SerializeField, Min(0)] private int minBuffs;
    [SerializeField, Min(0)] private int maxBuffs;

    [Header("Weights")]
    [SerializeField] private WaveBuffDropWeightProfile weightProfile;

    private readonly List<SubWaveBuffDropController> availableSlots = new();

    public void PrepareDropAssignments(IReadOnlyList<InfoAboutSubWave> subWaves)
    {
        availableSlots.Clear();

        if (subWaves == null || subWaves.Count == 0)
            return;

        int multiplier = enemyManager?.BuffDropCountMultiplier ?? 1;
        int baseCapacity = 0;
        for (int i = 0; i < subWaves.Count; i++)
        {
            InfoAboutSubWave subWave = subWaves[i];
            if (subWave == null)
                continue;

            SubWaveBuffDropController subWaveController =
                subWave.GetComponent<SubWaveBuffDropController>();
            if (subWaveController == null)
                continue;

            int enemyCount = multiplier == 1
                ? Mathf.Max(0, subWave.GetRewardEligibleEnemyCount())
                : CountBuffCarriers(subWave);
            baseCapacity += Mathf.Min(enemyCount, subWaveController.MaxBuffs);
            int capacity = ScaleCount(subWaveController.MaxBuffs, multiplier, enemyCount);
            subWaveController.PrepareForWave(enemyCount, this, capacity);
            for (int slot = 0; slot < capacity; slot++)
                availableSlots.Add(subWaveController);
        }

        if (availableSlots.Count == 0)
            return;

        if (weightProfile == null)
        {
            if (minBuffs > 0 || maxBuffs > 0)
            {
                Debug.LogWarning(
                    $"{nameof(WaveBuffDropController)} on {name} has no "
                    + $"{nameof(WaveBuffDropWeightProfile)} assigned.",
                    this);
            }

            return;
        }

        int requestedMin = Mathf.Min(minBuffs, baseCapacity);
        int requestedMax = Mathf.Min(
            Mathf.Max(minBuffs, maxBuffs),
            baseCapacity);
        if (minBuffs > baseCapacity)
        {
            Debug.LogWarning(
                $"{nameof(WaveBuffDropController)} on {name} requested "
                + $"at least {minBuffs} buffs, but subwaves can carry only "
                + $"{baseCapacity} before scaling.",
                this);
        }

        int buffCount = ScaleCount(Random.Range(requestedMin, requestedMax + 1), multiplier, availableSlots.Count);
        for (int i = 0; i < buffCount; i++)
        {
            int slotIndex = Random.Range(0, availableSlots.Count);
            SubWaveBuffDropController targetSubWave =
                availableSlots[slotIndex];
            availableSlots[slotIndex] = availableSlots[availableSlots.Count - 1];
            availableSlots.RemoveAt(availableSlots.Count - 1);
            targetSubWave.ReserveDropSlot();
        }
    }

    private static int ScaleCount(int count, int multiplier, int capacity) =>
        (int)System.Math.Min((long)count * multiplier, capacity);

    private static int CountBuffCarriers(InfoAboutSubWave subWave)
    {
        int count = Mathf.Max(0, subWave.GetRewardEligibleEnemyCount());
        if (subWave is TrajectoryEnemySubWave trajectory)
            return trajectory.GetConfiguredEnemyPrefab()?.CanContainBuff() == true ? count : 0;
        if (subWave is not DirectedEnemySubWave directed) return count;

        int eligible = 0;
        for (int i = 0; i < count; i++)
            if (directed.GetConfiguredEnemyPrefabForSlot(i)?.CanContainBuff() == true) eligible++;
        return eligible;
    }

    internal bool TrySelectReward(out Buff rewardPrefab)
    {
        rewardPrefab = null;
        if (weightProfile == null)
            return false;

        ParentShip player = playerController != null
            ? playerController.CurrentShip
            : null;
        WaveBuffDropRuntimeWeights runtimeWeights =
            weightProfile.CreateRuntimeWeights(
                player,
                playerController != null
                    ? playerController.GetTeamAbilityRecoveryNeed()
                    : 0f,
                enemyManager?.SuppressWeaponLevelDrops == true);
        if (!runtimeWeights.TryPick(out rewardPrefab))
            return false;

        return true;
    }

    private void OnValidate()
    {
        minBuffs = Mathf.Max(0, minBuffs);
        maxBuffs = Mathf.Max(minBuffs, maxBuffs);
    }
}
