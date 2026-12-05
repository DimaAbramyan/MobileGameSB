using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Infinite/Map Generation")]
public sealed class InfiniteMapConfig : ScriptableObject, ISerializationCallbackReceiver
{
    [Header("Routes")]
    [Range(1, 32)] public int gridWidth = 7;
    [Range(1, 32)] public int routeCount = 5;
    [Tooltip("Interior layers shared by Battle and Event nodes. Start and Finish are separate.")]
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
        if (rewardContentVersion >= 4 || rewardTiers == null) return;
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
        if (rewardContentVersion < 2) epic?.AddBuff(SelfAssemblyRunBuff.Key);
        if (rewardContentVersion < 3)
        {
            var rare = Array.Find(rewardTiers, tier => tier?.rarity == ContentRarity.Rare);
            rare?.AddBuff(EmergencyShieldRunBuff.Key);
            rare?.AddBuff(DangerCloseRunBuff.Key);
            rare?.AddBuff(RetaliationRunBuff.Key);
            rare?.AddBuff(TransmutationRunBuff.Key);
        }
        epic?.AddBuff(EnergyOverloadRunBuff.Key);
        epic?.AddBuff(CrystallizationRunBuff.Key);
        var legendary = Array.Find(rewardTiers, tier => tier?.rarity == ContentRarity.Legendary);
        legendary?.AddBuff(AbsoluteContourRunBuff.Key);
        legendary?.AddBuff(AnnihilationRunBuff.Key);
        rewardContentVersion = 4;
    }

    [Header("Node types")]
    [Tooltip("Interior nodes only. Empty keeps the legacy Battle-only layout. A zero weight disables a type.")]
    public InfiniteMapNodeRule[] nodeTypes = Array.Empty<InfiniteMapNodeRule>();
    public InfiniteMapConstraints constraints = new();
    [Header("Portal")]
    public bool portalEnabled = true;
    [Min(0f)] public float portalHardBattleWeightMultiplier = 2f;
    [Min(0f)] public float portalAnomalyBattleWeightMultiplier = 2f;
    [Min(0)] public int portalInfluenceDepth = 1;

    private bool CanGenerateBattle => nodeTypes == null || nodeTypes.Length == 0
        || Array.Exists(nodeTypes, rule => rule.type == InfiniteMapNodeType.Battle && rule.Enabled);

    [Header("Battle budget")]
    [Range(0f, 1f), Tooltip("Independent chance to flag a Battle node as hard, including the first and last nodes.")]
    public float hardBattleChance;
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
            BallisticAcceleratorRunBuff.Key, IncreasedCaliberRunBuff.Key, AbilityDamageRunBuff.Key, ConcentrationRunBuff.Key),
        new(ContentRarity.Rare, 28f, new(50, 75), new(4, 10), new(0, 0),
            "hull-regeneration", "shield-regeneration", "shield-upgrade", "metal-bonus", "hull-upgrade",
            ShieldDischargeRunBuff.Key, OverdriveRunBuff.Key, PowerSurgeRunBuff.Key, ExtraChargeRunBuff.Key, EnduranceRunBuff.Key, PrecisionRunBuff.Key,
            EmergencyShieldRunBuff.Key, DangerCloseRunBuff.Key, RetaliationRunBuff.Key, TransmutationRunBuff.Key),
        new(ContentRarity.Epic, 10f, new(75, 115), new(10, 16), new(0, 1),
            "second-chance", "evasive-reflex", GlassCannonRunBuff.Key, EnergyExchangeRunBuff.Key,
            AdventurerRunBuff.Key, EvolutionRunBuff.Key, SelfAssemblyRunBuff.Key, ResonanceRunBuff.Key, LensDistortionRunBuff.Key,
            EnergyOverloadRunBuff.Key, CrystallizationRunBuff.Key),
        new(ContentRarity.Legendary, 2f, new(115, 150), new(16, 25), new(1, 2),
            DevilsContractRunBuff.Key, OverclockRunBuff.Key, DeathDanceRunBuff.Key, ReversalRunBuff.Key, AbsoluteContourRunBuff.Key, AnnihilationRunBuff.Key)
    };

    public bool TryValidate(out string reason, bool ignoreConstraints = false)
    {
        if (!TryValidateTopology(out reason, ignoreConstraints)) return false;
        if (combatLayerCount == 0 || !CanGenerateBattle) return true;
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

    public bool TryValidateTopology(out string reason, bool ignoreConstraints = false)
    {
        if (gridWidth is < 1 or > 32 || routeCount is < 1 or > 32 || combatLayerCount is < 0 or > 64)
            reason = "Set grid width and route count to 1–32 and combat layers to 0–64.";
        else if (!IsProbability(straightWeight) || !IsProbability(leftWeight) || !IsProbability(rightWeight)
            || straightWeight + leftWeight + rightWeight <= 0f)
            reason = "Set movement weights from 0 to 1 with at least one positive weight.";
        else if (!IsWeight(portalHardBattleWeightMultiplier) || !IsWeight(portalAnomalyBattleWeightMultiplier)
            || portalInfluenceDepth < 0)
            reason = "Portal multipliers and influence depth must be nonnegative and finite.";
        else if (!IsProbability(hardBattleChance))
            reason = "Set Hard Battle Chance between 0 and 1.";
        else if (minimumIndependentLayers is < 0 or > 64)
            reason = "Set the desired independent lane length to 0–64 layers.";
        else
            return TryValidateNodeTypes(out reason, ignoreConstraints) && (ignoreConstraints || constraints?.enabled != true || constraints.Validate(nodeTypes, TotalLayers, out reason));
        return false;
    }

    private bool TryValidateNodeTypes(out string reason, bool ignoreConstraints)
    {
        reason = null;
        if (nodeTypes == null || nodeTypes.Length == 0) return true;
        var types = new System.Collections.Generic.HashSet<InfiniteMapNodeType>();
        bool enabled = false;
        foreach (var rule in nodeTypes)
        {
            if (rule == null || !Enum.IsDefined(typeof(InfiniteMapNodeType), rule.type) || !types.Add(rule.type)
                || !IsWeight(rule.weight) || rule.minimum < 0 || rule.maximum < rule.minimum)
            {
                reason = "Use unique node types and valid weights and limits.";
                return false;
            }
            enabled |= rule.Enabled;
        }
        if (!enabled && combatLayerCount > 0 && (ignoreConstraints || constraints?.enabled != true))
            reason = "Enable at least one interior node type.";
        return reason == null;
    }

    internal static bool IsWeight(float value) => float.IsFinite(value) && value >= 0f;
    internal static bool IsRange(Vector2Int value, int limit = int.MaxValue) =>
        value.x >= 0 && value.x <= value.y && value.y <= limit;
    private static bool IsProbability(float value) => value >= 0f && value <= 1f;
}

[Serializable]
public sealed class InfiniteMapNodeRule
{
    public InfiniteMapNodeType type;
    [Min(0)] public float weight = 1f;
    [Min(0)] public int minimum;
    [Min(0)] public int maximum = 2048;
    public InfiniteNodeDistribution distribution = new();
    [HideInInspector] // Legacy standalone previews without a mode-level event catalog.
    public string eventId = "event.pending";

    internal bool Enabled => weight > 0f && maximum > 0;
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
