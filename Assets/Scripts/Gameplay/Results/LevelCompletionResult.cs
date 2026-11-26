using System;
using UnityEngine;

// One instance per successful battle, owned by WaveManager, independent of result windows.
public sealed class LevelCompletionResult
{
    private readonly LevelProgressService progress;
    private readonly PlayerResourceWallet wallet;
    private readonly LevelConfig level;
    private bool commitAttempted;
    private readonly string completionId;

    public int LevelIndex { get; }
    public float Points { get; }
    public float MaxPoints { get; }
    public float Bonuses { get; }
    public float MaxBonuses { get; }
    public bool AlreadyCompleted { get; }
    public int GoldReward { get; }
    public int ChipReward { get; }
    public bool RewardsApplied { get; private set; }
    public FragmentRewardReceipt FragmentRewards { get; private set; }
    public CosmeticRewardReceipt CosmeticRewards { get; private set; }
    public SavePersistenceStatus PersistenceStatus => wallet.PersistenceStatus;
    public event Action<SavePersistenceStatus> PersistenceStatusChanged
    {
        add => wallet.PersistenceStatusChanged += value;
        remove => wallet.PersistenceStatusChanged -= value;
    }

    public LevelCompletionResult(LevelConfig level, int levelIndex,
        LevelProgressService progress, PlayerResourceWallet wallet)
        : this(level, levelIndex, progress, wallet, Guid.NewGuid().ToString("N")) { }

    public LevelCompletionResult(LevelConfig level, int levelIndex,
        LevelProgressService progress, PlayerResourceWallet wallet, string completionId)
    {
        this.completionId = string.IsNullOrWhiteSpace(completionId) ? Guid.NewGuid().ToString("N") : completionId;
        this.level = level;
        this.progress = progress ?? throw new ArgumentNullException(nameof(progress));
        this.wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
        LevelIndex = levelIndex;
        Points = PointsCollector.Points;
        MaxPoints = PointsCollector.MaxPoints;
        Bonuses = PointsCollector.Bonuses;
        MaxBonuses = PointsCollector.MaxBonuses;
        AlreadyCompleted = level != null ? progress.IsLevelCompleted(level) : progress.IsLevelCompleted(levelIndex);
        GoldReward = level != null ? Mathf.Max(0, level.GoldReward) : 0;
        ChipReward = level != null && !AlreadyCompleted ? Mathf.Max(0, level.CoreReward) : 0;
    }

    internal void Commit()
    {
        if (commitAttempted) return;
        // A failed flush retries persistence, never the reward calculation or grant.
        commitAttempted = true;
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly) return;

        RewardsApplied = progress.CommitCompletion(level, LevelIndex, GoldReward, ChipReward, wallet,
            completionId, out var fragments, out var cosmetics);
        FragmentRewards = fragments;
        CosmeticRewards = cosmetics;
    }
}
