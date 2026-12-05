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
    public InfiniteCompositionWavePlan composition;
}

[Serializable]
public sealed class InfiniteLevelPlan
{
    public long levelIndex;
    public int levelSeed, generatorVersion;
    public string catalogId;
    public int catalogVersion;
    public double threatBudget;
    public int compositionVersion, baseBudget;
    public string difficultyCurveId;
    public bool isHardBattle;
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
    // Newest first, independent of the current battle plan and of asset references.
    public List<string> recentBlueprintIds = new();
    public List<InfiniteSectorModifier> pendingSectorModifiers = new();
    public int eventUsageVersion;
    public List<InfiniteEventUsage> eventUsage = new();
    [NonSerialized] internal bool sectorTransitionPending;
    public InfiniteRunPhase phase = InfiniteRunPhase.Initializing;
    public InfiniteDifficultyContext difficulty;
    public InfiniteLevelPlan level;
    [UnityEngine.SerializeReference] public InfiniteMapGraph sector;
    [UnityEngine.SerializeReference] public InfiniteEventState activeEvent;
    [UnityEngine.SerializeReference] public InfiniteMerchantVisit activeMerchant;
    [UnityEngine.SerializeReference] public InfiniteShipSelectionIntent shipSelection;
    public RunBuffState runBuffs = new();
    [UnityEngine.SerializeReference] public List<InfiniteBattleEffect> battleEffects = new();
    public long levelMetalCollected;
    public InfiniteLevelRewardReceipt levelReward;
    public bool HasLevelReward => levelReward?.settled == true;

    internal void EnsureEventUsage()
    {
        if (eventUsageVersion != 0) return;
        eventUsage ??= new();
        if (sector?.nodes != null)
            foreach (var node in sector.nodes)
                if (node?.type == InfiniteMapNodeType.Event && node.state is InfiniteMapNodeState.Current or InfiniteMapNodeState.Completed
                    && !string.IsNullOrWhiteSpace(node.eventData?.eventId))
                    RecordEvent(node.eventData.eventId);
        eventUsageVersion = 1;
    }

    internal void RecordEvent(string id)
    {
        var entry = eventUsage.Find(item => item.eventId == id);
        if (entry == null) eventUsage.Add(new InfiniteEventUsage { eventId = id, count = 1 });
        else if (entry.count < int.MaxValue) entry.count++;
    }

    public bool TryQueueSectorModifiers(IReadOnlyList<InfiniteSectorModifier> modifiers, out string reason)
    {
        reason = "Sector modifiers require an active Infinite sector.";
        if (sector == null || sectorTransitionPending
            || phase is not (InfiniteRunPhase.Playing or InfiniteRunPhase.LevelCompleted or InfiniteRunPhase.BetweenLevels))
            return false;
        reason = "Invalid sector modifiers or too many queued modifiers.";
        if (!InfiniteSectorGenerationParameters.ValidateModifiers(modifiers)
            || (modifiers?.Count ?? 0) > InfiniteSectorGenerationParameters.MaximumModifiers - (pendingSectorModifiers?.Count ?? 0))
            return false;
        if (modifiers != null) (pendingSectorModifiers ??= new()).AddRange(modifiers);
        reason = null;
        return true;
    }

    public InfiniteRunState Copy() => UnityEngine.JsonUtility.FromJson<InfiniteRunState>(UnityEngine.JsonUtility.ToJson(this));
}
