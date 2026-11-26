using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Infinite/Map Generation")]
public sealed class InfiniteMapConfig : ScriptableObject, ISerializationCallbackReceiver
{
    [Header("Routes")]
    [Range(1, 32)] public int gridWidth = 7;
    [Range(1, 32)] public int routeCount = 5;
    [Range(0, 64)] public int combatLayerCount = 6;
    [Tooltip("Relative movement weights. At boundaries or when approaching Finish, a move with zero weight can be used if no weighted move is possible.")]
    [Range(0f, 1f)] public float straightWeight = .5f;
    [Range(0f, 1f)] public float leftWeight = .25f;
    [Range(0f, 1f)] public float rightWeight = .25f;
    [Tooltip("Desired number of consecutive combat layers on an independent lane. Bounded retries favor this target when attainable.")]
    [Range(0, 64)] public int minimumIndependentLayers = 3;
    public int previewSeed = 53;
    [SerializeField, HideInInspector] private int layerCount; // Legacy total, including Start and Finish.
    [SerializeField, HideInInspector] private int rewardContentVersion;
    internal int TotalLayers => combatLayerCount + 2;

    public void OnBeforeSerialize() { }

    public void OnAfterDeserialize()
    {
        if (layerCount >= 2)
        {
            combatLayerCount = layerCount - 2;
            layerCount = 0;
        }
        if (rewardContentVersion >= 2 || rewardTiers == null) return;
        var epic = Array.Find(rewardTiers, tier => tier?.rarity == ContentRarity.Epic);
        if (rewardContentVersion < 1)
        {
            var common = Array.Find(rewardTiers, tier => tier?.rarity == ContentRarity.Common);
            if (common?.runBuffIds != null && Array.IndexOf(common.runBuffIds, ExtraChargeRunBuff.Key) >= 0)
            {
                common.runBuffIds = Array.FindAll(common.runBuffIds, id => id != ExtraChargeRunBuff.Key);
                Array.Find(rewardTiers, tier => tier?.rarity == ContentRarity.Rare)?.AddBuff(ExtraChargeRunBuff.Key);
            }
            epic?.AddBuff(EvolutionRunBuff.Key);
        }
        epic?.AddBuff(SelfAssemblyRunBuff.Key);
        rewardContentVersion = 2;
    }

    [Header("Battle budget")]
    [Tooltip("Absolute budget by progress from the first to the last combat layer (0 to 1).")]
    public AnimationCurve battleBudget = AnimationCurve.Linear(0f, 10f, 1f, 24f);
    [Tooltip("Fraction added to the budget. For example, −0.15 to 0.15 gives ±15%.")]
    public Vector2 budgetDeviation = new(-.15f, .15f);

    [Header("Anomalies")]
    public BattleAnomalyCatalog anomalyCatalog;
    [Range(0f, 1f)] public float firstAnomalyChance = .2f;
    [Range(0f, 1f)] public float lastAnomalyChance = .65f;
    [Tooltip("Inclusive minimum and maximum requested counts. Compatibility may reduce the result.")]
    public Vector2Int firstAnomalyCount = new(1, 1);
    public Vector2Int lastAnomalyCount = new(1, 3);

    [Header("Reward sources")]
    public InfiniteModeConfig infiniteMode;
    public HullCatalog hullCatalog;
    public WeaponCatalog weaponCatalog;
    [Header("Reward type weights")]
    [Min(0)] public float resourceWeight = 60f;
    [Min(0)] public float runBuffWeight = 25f;
    [Min(0)] public float blueprintWeight = 15f;
    [Tooltip("Relative rarity weights within each reward type and resource amounts for that rarity.")]
    public InfiniteMapRewardTier[] rewardTiers =
    {
        new(ContentRarity.Common, 60f, new(30, 50), new(0, 0), new(0, 0),
            "ability-cooldown", "fire-rate", "kinetic-damage", "plasma-damage", "pickup-radius",
            BallisticAcceleratorRunBuff.Key, IncreasedCaliberRunBuff.Key, AbilityDamageRunBuff.Key),
        new(ContentRarity.Rare, 28f, new(50, 75), new(4, 10), new(0, 0),
            "hull-regeneration", "shield-regeneration", "shield-upgrade", "metal-bonus", "hull-upgrade",
            ShieldDischargeRunBuff.Key, OverdriveRunBuff.Key, PowerSurgeRunBuff.Key, ExtraChargeRunBuff.Key),
        new(ContentRarity.Epic, 10f, new(75, 115), new(10, 16), new(0, 1),
            "second-chance", "evasive-reflex", GlassCannonRunBuff.Key, EnergyExchangeRunBuff.Key,
            AdventurerRunBuff.Key, EvolutionRunBuff.Key, SelfAssemblyRunBuff.Key),
        new(ContentRarity.Legendary, 2f, new(115, 150), new(16, 25), new(1, 2),
            DevilsContractRunBuff.Key, OverclockRunBuff.Key)
    };

    public bool TryValidate(out string reason)
    {
        if (!TryValidateTopology(out reason)) return false;
        if (combatLayerCount == 0) return true;
        if (battleBudget == null || battleBudget.length == 0 || !float.IsFinite(budgetDeviation.x)
            || !float.IsFinite(budgetDeviation.y) || budgetDeviation.x <= -1f || budgetDeviation.x > budgetDeviation.y)
            reason = "Set a battle budget curve and an ordered deviation range above −100%.";
        else if (!IsProbability(firstAnomalyChance) || !IsProbability(lastAnomalyChance)
            || !IsRange(firstAnomalyCount, BattleAnomalyPlan.MaximumCount) || !IsRange(lastAnomalyCount, BattleAnomalyPlan.MaximumCount))
            reason = "Set anomaly probabilities from 0 to 1 and valid count ranges.";
        else if (anomalyCatalog == null && Mathf.Max(firstAnomalyChance, lastAnomalyChance) > 0f
            && Mathf.Max(firstAnomalyCount.y, lastAnomalyCount.y) > 0)
            reason = "Assign an anomaly catalog or disable anomalies.";
        else if (!IsWeight(resourceWeight) || !IsWeight(runBuffWeight) || !IsWeight(blueprintWeight)
            || (double)resourceWeight + runBuffWeight + blueprintWeight <= 0d)
            reason = "Reward type weights must be finite and non-negative. Give at least one type a positive weight.";
        return reason == null;
    }

    public bool TryValidateTopology(out string reason)
    {
        if (gridWidth is < 1 or > 32 || routeCount is < 1 or > 32 || combatLayerCount is < 0 or > 64)
            reason = "Set grid width and route count to 1–32 and combat layers to 0–64.";
        else if (!IsProbability(straightWeight) || !IsProbability(leftWeight) || !IsProbability(rightWeight)
            || straightWeight + leftWeight + rightWeight <= 0f)
            reason = "Set movement weights from 0 to 1 with at least one positive weight.";
        else if (minimumIndependentLayers is < 0 or > 64)
            reason = "Set the desired independent lane length to 0–64 layers.";
        else
            reason = null;
        return reason == null;
    }

    internal static bool IsWeight(float value) => float.IsFinite(value) && value >= 0f;
    internal static bool IsRange(Vector2Int value, int limit = int.MaxValue) =>
        value.x >= 0 && value.x <= value.y && value.y <= limit;
    private static bool IsProbability(float value) => value >= 0f && value <= 1f;
}

[Serializable]
public sealed class InfiniteMapRewardTier
{
    public ContentRarity rarity;
    [Min(0)] public float resourceWeight;
    [Min(0)] public float runBuffWeight;
    [Min(0)] public float blueprintWeight;
    public Vector2Int metal;
    public Vector2Int gold;
    public Vector2Int chips;
    [Tooltip("Stable IDs from the Infinite run buff catalog.")]
    public string[] runBuffIds = Array.Empty<string>();

    public InfiniteMapRewardTier(ContentRarity rarity, float weight, Vector2Int metal, Vector2Int gold,
        Vector2Int chips, params string[] runBuffIds)
    {
        this.rarity = rarity;
        resourceWeight = runBuffWeight = blueprintWeight = weight;
        this.metal = metal;
        this.gold = gold;
        this.chips = chips;
        this.runBuffIds = runBuffIds;
    }

    internal float Weight(InfiniteMapRewardType type) => type switch
    {
        InfiniteMapRewardType.Resources => resourceWeight,
        InfiniteMapRewardType.RunBuff => runBuffWeight,
        InfiniteMapRewardType.Blueprint => blueprintWeight,
        _ => 0f
    };

    internal void AddBuff(string id)
    {
        runBuffIds ??= Array.Empty<string>();
        if (Array.IndexOf(runBuffIds, id) >= 0) return;
        Array.Resize(ref runBuffIds, runBuffIds.Length + 1);
        runBuffIds[^1] = id;
    }
}
