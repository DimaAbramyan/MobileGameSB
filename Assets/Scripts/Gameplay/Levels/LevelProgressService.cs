using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class LevelProgressService
{
    private readonly SaveManager saveManager;
    [Zenject.InjectOptional] private FragmentRewardService fragmentRewards;
    [Zenject.InjectOptional] private CosmeticService cosmetics;
    private readonly HashSet<int> completedLevelIds = new HashSet<int>();
    private readonly HashSet<long> completedDifficultyKeys = new();
    private bool loaded;

    public LevelProgressService() : this(new SaveManager()) { }

    [Zenject.Inject]
    public LevelProgressService(SaveManager saveManager)
    {
        this.saveManager = saveManager ?? throw new ArgumentNullException(nameof(saveManager));
    }

    public bool IsLevelCompleted(LevelConfig level)
    {
        return level != null && IsLevelCompleted(level.Id, level.Difficulty);
    }

    public bool IsLevelCompleted(int levelId)
    {
        return IsLevelCompleted(levelId, LevelDifficulty.Normal);
    }

    public bool IsLevelCompleted(int levelId, LevelDifficulty difficulty)
    {
        EnsureLoaded();
        return difficulty == LevelDifficulty.Normal
            ? completedLevelIds.Contains(levelId)
            : completedDifficultyKeys.Contains(GetDifficultyKey(levelId, difficulty));
    }

    public bool CanStartLevel(LevelConfig level)
    {
        EnsureLoaded();

        if (level == null)
            return false;

        LevelConfig requiredLevel = level.RequiredLevel;
        return requiredLevel == null
            || IsLevelCompleted(requiredLevel);
    }

    public void MarkLevelCompleted(LevelConfig level)
    {
        if (level == null)
            return;

        MarkLevelCompleted(level.Id, level.Difficulty);
    }

    public void MarkLevelCompleted(int levelId)
    {
        MarkLevelCompleted(levelId, LevelDifficulty.Normal);
    }

    public void MarkLevelCompleted(int levelId, LevelDifficulty difficulty)
    {
        EnsureLoaded();

        if (saveManager.PersistenceStatus == SavePersistenceStatus.ReadOnly)
            return;

        if (levelId < 0 || difficulty < LevelDifficulty.Normal || difficulty > LevelDifficulty.Extreme)
            return;

        bool added = difficulty == LevelDifficulty.Normal
            ? completedLevelIds.Add(levelId)
            : completedDifficultyKeys.Add(GetDifficultyKey(levelId, difficulty));
        if (!added)
            return;

        Save();
    }

    public int CompletedCount
    {
        get
        {
            EnsureLoaded();
            return completedLevelIds.Count;
        }
    }

    public IReadOnlyCollection<int> CompletedLevelIds
    {
        get
        {
            EnsureLoaded();
            return completedLevelIds;
        }
    }

    public void ResetProgress()
    {
        completedLevelIds.Clear();
        completedDifficultyKeys.Clear();
        loaded = true;

        Save();
    }

    internal bool CommitCompletion(LevelConfig level, int fallbackId, int gold, int chips, PlayerResourceWallet wallet, out FragmentRewardReceipt fragmentResult)
        => CommitCompletion(level, fallbackId, gold, chips, wallet, Guid.NewGuid().ToString("N"), out fragmentResult, out _);

    internal bool CommitCompletion(LevelConfig level, int fallbackId, int gold, int chips, PlayerResourceWallet wallet,
        string completionId, out FragmentRewardReceipt fragmentResult, out CosmeticRewardReceipt cosmeticResult)
    {
        fragmentResult = null;
        cosmeticResult = null;
        if (saveManager.PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;
        if (!ReferenceEquals(saveManager, wallet.Persistence)) throw new InvalidOperationException("Battle services must share SaveManager.");
        int id = level != null ? level.Id : fallbackId;
        LevelDifficulty difficulty = level != null ? level.Difficulty : LevelDifficulty.Normal;
        FragmentRewardReceipt resolved = null;
        CosmeticRewardReceipt resolvedCosmetics = null;
        if (cosmetics != null && !ReferenceEquals(cosmetics.Persistence, saveManager))
            throw new InvalidOperationException("Cosmetic rewards must share SaveManager.");
        string cosmeticRewardId = $"cosmetic-completion:{id}:{(int)difficulty}:{completionId}";
        if (fragmentRewards != null && !ReferenceEquals(fragmentRewards.Persistence, saveManager))
            throw new InvalidOperationException("Fragment rewards must share SaveManager.");
        saveManager.UpdateProfile(data =>
        {
            var old = data.progression.content.cosmeticRewards.Find(x => x.rewardId == cosmeticRewardId);
            if (old != null) { resolvedCosmetics = old; return; }
            var savedLevels = data.progression.levels;
            bool completed = difficulty == LevelDifficulty.Normal ? savedLevels.completedLevelIds.Contains(id)
                : savedLevels.completedDifficultyKeys.Contains(GetDifficultyKey(id, difficulty));
            bool firstClear = !HasReceivedLevelFragments(data, id);
            if (level != null && level.CosmeticRewards != null && level.CosmeticRewards.Count > 0)
            {
                if (cosmetics != null)
                    resolvedCosmetics = cosmetics.ApplyToProfile(data, cosmeticRewardId, level.CosmeticRewards, firstClear);
                else
                {
                    resolvedCosmetics = new CosmeticRewardReceipt { rewardId = cosmeticRewardId };
                    resolvedCosmetics.entries.Add(new CosmeticEntryResult { issue = CosmeticRewardIssue.ServiceUnavailable });
                    data.progression.content.cosmeticRewards.Add(resolvedCosmetics);
                    Debug.LogError("Cosmetic rewards configured without CosmeticService.");
                }
            }
            if (!HasReceivedLevelFragments(data, id) && level != null && level.FragmentRewards != null && level.FragmentRewards.Count > 0)
            {
                string rewardId = $"level-first:{id}";
                resolved = fragmentRewards != null ? fragmentRewards.ApplyToProfile(data, rewardId, level.FragmentRewards)
                    : FragmentRewardService.Failure(rewardId, FragmentRewardIssue.ServiceUnavailable);
            }
            data.progression.resources.gold += gold;
            data.progression.resources.cores += completed ? 0 : chips;
            var levels = data.progression.levels;
            if (difficulty == LevelDifficulty.Normal)
            { if (!levels.completedLevelIds.Contains(id)) levels.completedLevelIds.Add(id); }
            else
            {
                long key = GetDifficultyKey(id, difficulty);
                if (!levels.completedDifficultyKeys.Contains(key)) levels.completedDifficultyKeys.Add(key);
            }
            data.runState = new RunStateSaveData();
        });
        fragmentRewards?.ReportGranted(resolved, "level_first_clear");
        fragmentResult = resolved;
        cosmeticResult = resolvedCosmetics;
        if (resolvedCosmetics != null) cosmetics?.NotifyChanged();
        loaded = false;
        wallet.RefreshFromPersistence(true);
        return true; // Applied in memory; PersistenceStatus reports durability separately.
    }

    // Fragment first-clear is level-wide. Difficulty progress and other rewards keep their own rules.
    private static bool HasReceivedLevelFragments(PlayerSaveData data, int id)
    {
        var levels = data.progression.levels;
        if (levels.completedLevelIds.Contains(id)
            || levels.completedDifficultyKeys.Contains(GetDifficultyKey(id, LevelDifficulty.Hard))
            || levels.completedDifficultyKeys.Contains(GetDifficultyKey(id, LevelDifficulty.Extreme))) return true;

        // Preserve receipts from the earlier per-difficulty format, even without a progress marker.
        string canonical = $"level-first:{id}";
        foreach (var receipt in data.progression.content.fragmentRewards)
        {
            if (receipt.rewardId == canonical) return true;
            for (int difficulty = (int)LevelDifficulty.Normal; difficulty <= (int)LevelDifficulty.Extreme; difficulty++)
                if (receipt.rewardId == $"{canonical}:{difficulty}") return true;
        }
        return false;
    }

    private void EnsureLoaded()
    {
        if (loaded)
            return;

        loaded = true;
        completedLevelIds.Clear();
        completedDifficultyKeys.Clear();

        LevelProgressSaveData data = saveManager.ReadProgression().levels;

        // Older saves contain only level IDs; those remain Normal completions.
        data.completedLevelIds ??= new List<int>();
        for (int i = 0; i < data.completedLevelIds.Count; i++)
        {
            int id = data.completedLevelIds[i];
            if (id >= 0)
                completedLevelIds.Add(id);
        }

        if (data.completedDifficultyKeys != null)
        {
            for (int i = 0; i < data.completedDifficultyKeys.Count; i++)
            {
                long key = data.completedDifficultyKeys[i];
                uint difficulty = (uint)key;
                if (key >= 0 && difficulty >= (uint)LevelDifficulty.Hard
                    && difficulty <= (uint)LevelDifficulty.Extreme)
                    completedDifficultyKeys.Add(key);
            }
        }
    }

    private void Save()
    {
        var data = new LevelProgressSaveData
        {
            completedLevelIds = new List<int>(completedLevelIds),
            completedDifficultyKeys = new List<long>(completedDifficultyKeys)
        };
        saveManager.UpdateProgression(progress => progress.levels = data, true);
    }

    private static long GetDifficultyKey(int levelId, LevelDifficulty difficulty)
    {
        return ((long)levelId << 32) | (uint)difficulty;
    }

}
