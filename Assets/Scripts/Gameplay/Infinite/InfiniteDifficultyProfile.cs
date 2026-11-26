using UnityEngine;

[CreateAssetMenu(menuName = "Game/Infinite/Difficulty Profile")]
public sealed class InfiniteDifficultyProfile : ScriptableObject
{
    [Tooltip("Stable save identifier. Do not change for an existing profile.")]
    public string id;
    [Min(1)] public int version = 1;
    [Header("Preparation")]
    public UnityEngine.Localization.LocalizedString displayName;
    public UnityEngine.Localization.LocalizedString description;
    public UnityEngine.Localization.LocalizedString growthDescription;
    [Min(0)] public int entryMetalCost;
    [Tooltip("Presentation target only. No economy multiplier is applied until the reward pipeline supports it.")]
    [Min(1)] public float plannedRewardMultiplier = 1;
    [Header("Generation")]
    [Min(.01f)] public float initialThreatBudget = 10;
    [Min(0)] public float threatGrowthPerLevel = 1;
    [Tooltip("Reserved for a future encounter generator; not applied to existing enemy stats.")]
    [Min(.01f)] public float enemyStatScaling = 1;
    public InfiniteMechanics allowedMechanics = InfiniteMechanics.All;
    [Min(0)] public int encounterComplexity = 1;
    [Min(1)] public int maxConcurrentThreats = 96;
    public InfiniteDifficultyContext Snapshot() => new()
    {
        profileId = id, profileVersion = version, initialThreatBudget = initialThreatBudget,
        threatGrowthPerLevel = threatGrowthPerLevel, enemyStatScaling = enemyStatScaling,
        allowedMechanics = allowedMechanics, encounterComplexity = encounterComplexity,
        maxConcurrentThreats = maxConcurrentThreats
    };
}
