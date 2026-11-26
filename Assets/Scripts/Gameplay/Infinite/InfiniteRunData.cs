using System;
using System.Collections.Generic;

public enum InfiniteRunPhase
{
    Initializing, GeneratingLevel, Playing, LevelCompleted, BetweenLevels, RunDefeated, RunAbandoned
}

[Flags]
public enum InfiniteMechanics { Basic = 1, ChildAttacks = 2, Lasers = 4, Composite = 8, All = 15 }

[Serializable]
public sealed class InfiniteDifficultyContext
{
    public string profileId;
    public int profileVersion = 1;
    public double initialThreatBudget = 10, threatGrowthPerLevel = 1;
    public float enemyStatScaling = 1;
    public InfiniteMechanics allowedMechanics = InfiniteMechanics.All;
    public int encounterComplexity = 1, maxConcurrentThreats = 96;
    public double ThreatAt(long level) => initialThreatBudget + (level - 1d) * threatGrowthPerLevel;
    public bool IsValid => !string.IsNullOrWhiteSpace(profileId) && profileVersion > 0
        && double.IsFinite(initialThreatBudget) && initialThreatBudget > 0
        && double.IsFinite(threatGrowthPerLevel) && threatGrowthPerLevel >= 0
        && float.IsFinite(enemyStatScaling) && enemyStatScaling > 0
        && encounterComplexity >= 0 && maxConcurrentThreats > 0;
}

[Serializable]
public sealed class InfinitePlannedWave
{
    public string templateId;
    public int templateVersion = 1;
    public int seed;
}

[Serializable]
public sealed class InfiniteLevelPlan
{
    public long levelIndex;
    public int levelSeed, generatorVersion;
    public string catalogId;
    public int catalogVersion;
    public double threatBudget;
    public List<InfinitePlannedWave> waves = new();
    public BattleAnomalyPlan anomalyPlan;
    public int baseGoldReward;
}

[Serializable]
public sealed class InfiniteRunState
{
    public string entryId;
    public int version = 1, runSeed, generatorVersion = 1, currentWaveIndex;
    public long currentLevelIndex = 1;
    public InfiniteRunPhase phase = InfiniteRunPhase.Initializing;
    public InfiniteDifficultyContext difficulty;
    public InfiniteLevelPlan level;
    public RunBuffState runBuffs = new();
    public long levelMetalCollected;
    public InfiniteLevelRewardReceipt levelReward;
    public bool HasLevelReward => levelReward?.settled == true;
    public InfiniteRunState Copy() => UnityEngine.JsonUtility.FromJson<InfiniteRunState>(UnityEngine.JsonUtility.ToJson(this));
}
