using System;
using System.Collections.Generic;
using UnityEngine;

internal static class InfiniteMapContentGenerator
{
    private sealed class RewardTier
    {
        public InfiniteMapRewardTier settings;
        public string[] buffIds;
        public readonly List<CraftContentDefinition> blueprints = new();

        public double Weight(InfiniteMapRewardType type) => type switch
        {
            InfiniteMapRewardType.RunBuff when buffIds.Length == 0 => 0d,
            InfiniteMapRewardType.Blueprint when blueprints.Count == 0 => 0d,
            _ => settings.Weight(type)
        };
    }

    internal static void Populate(InfiniteMapGraph graph, InfiniteMapConfig config, ActiveAbility first, ActiveAbility second,
        RunBuffState runBuffs, bool hasLaserWeapon)
    {
        if (!Array.Exists(graph.nodes, node => node.layer > 0 && node.layer < graph.layerCount - 1
            && node.type == InfiniteMapNodeType.Battle)) return;
        var tiers = BuildRewardTiers(config, first, second, runBuffs, hasLaserWeapon);
        double runBuffWeight = tiers.Exists(tier => tier.Weight(InfiniteMapRewardType.RunBuff) > 0d) ? config.runBuffWeight : 0d;
        if (config.resourceWeight + runBuffWeight + config.blueprintWeight == 0d)
            throw new ArgumentException("No reward type has eligible rewards for the selected team.");
        ulong seed = unchecked((uint)graph.seed);
        var difficulty = new InfiniteRandomStream(seed ^ 0x4D41504449464649UL);
        PopulateAnomalies(graph, config);
        var rewards = new InfiniteRandomStream(seed ^ 0x4D41505245574152UL);

        foreach (var node in graph.nodes)
        {
            if (node.layer == 0 || node.layer == graph.layerCount - 1) continue;
            float progress = (node.layer - 1f) / Mathf.Max(1, graph.layerCount - 3);
            float deviation = Mathf.Lerp(config.budgetDeviation.x, config.budgetDeviation.y, (float)difficulty.Unit());
            // Reserve the same substreams even when an interior slot becomes an Event.
            var nodeReward = new InfiniteRandomStream(rewards.Next());
            if (node.battle == null) continue;
            node.battle.budget = config.battleBudget.Evaluate(progress) * (1f + deviation);
            if (!float.IsFinite(node.battle.budget) || node.battle.budget <= 0f)
                throw new ArgumentException($"Battle budget must be finite and positive at layer {node.layer + 1}.");
            node.battle.difficulty = config.infiniteMode != null ? config.infiniteMode.difficulty : null;
            node.battle.reward = SelectReward(config, tiers, runBuffWeight, ref nodeReward);
        }
    }

    internal static void PopulateAnomalies(InfiniteMapGraph graph, InfiniteMapConfig config)
    {
        if (config.anomalyCatalog == null) return;
        var random = new InfiniteRandomStream(unchecked((uint)graph.seed) ^ 0x4D4150414E4F4D41UL);
        foreach (var node in graph.nodes)
        {
            if (node.layer == 0 || node.layer == graph.layerCount - 1) continue;
            var nodeRandom = new InfiniteRandomStream(random.Next());
            if (node.battle == null) continue;
            float progress = (node.layer - 1f) / Mathf.Max(1, graph.layerCount - 3);
            node.battle.anomalyPlan = SelectAnomalies(config, progress, ref nodeRandom, graph.generationParameters, node.portalAnomalyRoll);
        }
    }

    private static BattleAnomalyPlan SelectAnomalies(InfiniteMapConfig config, float progress, ref InfiniteRandomStream random,
        InfiniteSectorGenerationParameters parameters, int portalRoll)
    {
        double probability = Mathf.Lerp(config.firstAnomalyChance, config.lastAnomalyChance, progress);
        double roll = random.Unit();
        if (portalRoll == 1 || portalRoll == 0 && roll >= probability) return null;
        int min = Mathf.RoundToInt(Mathf.Lerp(config.firstAnomalyCount.x, config.lastAnomalyCount.x, progress));
        int max = Mathf.RoundToInt(Mathf.Lerp(config.firstAnomalyCount.y, config.lastAnomalyCount.y, progress));
        int count = PickAmount(new Vector2Int(min, max), ref random);
        if (count == 0) return null;
        var plan = config.anomalyCatalog.Generate(unchecked((int)random.Next()), count, parameters);
        return plan.HasAnomalies ? plan : null;
    }

    private static List<RewardTier> BuildRewardTiers(InfiniteMapConfig config, ActiveAbility first, ActiveAbility second,
        RunBuffState runBuffs, bool hasLaserWeapon)
    {
        if (config.rewardTiers == null || config.rewardTiers.Length == 0)
            throw new ArgumentException("Configure at least one reward rarity.");
        var buffs = config.infiniteMode != null ? config.infiniteMode.runBuffCatalog : null;
        if (config.runBuffWeight > 0f && (buffs == null || !buffs.Validate(out _)))
            throw new ArgumentException("Assign an Infinite mode with a valid run buff catalog.");
        if (config.blueprintWeight > 0f && (config.hullCatalog == null || config.weaponCatalog == null))
            throw new ArgumentException("Assign the hull and weapon catalogs for blueprint rewards.");

        var tiers = new List<RewardTier>(config.rewardTiers.Length);
        var rarities = new HashSet<ContentRarity>();
        foreach (var settings in config.rewardTiers)
        {
            if (settings == null || !Enum.IsDefined(typeof(ContentRarity), settings.rarity) || !rarities.Add(settings.rarity)
                || !InfiniteMapConfig.IsWeight(settings.resourceWeight) || !InfiniteMapConfig.IsWeight(settings.runBuffWeight)
                || !InfiniteMapConfig.IsWeight(settings.blueprintWeight))
                throw new ArgumentException("Use unique reward rarities with finite, non-negative weights.");
            if (config.resourceWeight > 0f && settings.resourceWeight > 0f &&
                (!InfiniteMapConfig.IsRange(settings.metal) || !InfiniteMapConfig.IsRange(settings.gold)
                    || !InfiniteMapConfig.IsRange(settings.chips) || (settings.metal.y | settings.gold.y | settings.chips.y) == 0))
                throw new ArgumentException($"{settings.rarity} resource rewards need ordered ranges with a positive maximum.");

            var tier = new RewardTier { settings = settings, buffIds = Array.Empty<string>() };
            if (config.runBuffWeight > 0f && settings.runBuffWeight > 0f && settings.runBuffIds != null)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var eligible = new List<string>();
                foreach (string id in settings.runBuffIds)
                {
                    if (string.IsNullOrWhiteSpace(id) || !buffs.TryGet(id, out var definition) || !ids.Add(id))
                        throw new ArgumentException($"Invalid or repeated run buff ID '{id}' in {settings.rarity} rewards.");
                    int level = runBuffs?.buffs?.Find(progress => progress.id == id)?.level ?? 0;
                    if (level < definition.MaximumLevel && definition.SupportsMode(BattleMode.Infinite)
                        && (!definition.RequiresLaserWeapon || hasLaserWeapon)
                        && (definition.CanOffer(first, runBuffs) || definition.CanOffer(second, runBuffs)))
                        eligible.Add(id);
                }
                tier.buffIds = eligible.ToArray();
                Array.Sort(tier.buffIds, StringComparer.Ordinal);
            }
            tiers.Add(tier);
        }

        if (config.blueprintWeight > 0f)
        {
            var catalog = new ContentCatalogService(config.hullCatalog, config.weaponCatalog);
            foreach (var hull in catalog.Hulls) AddBlueprint(tiers, hull);
            foreach (var weapon in catalog.Weapons) AddBlueprint(tiers, weapon);
            foreach (var tier in tiers)
                tier.blueprints.Sort((a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
        }
        tiers.Sort((a, b) => a.settings.rarity.CompareTo(b.settings.rarity));
        RequireTier(tiers, InfiniteMapRewardType.Resources, config.resourceWeight);
        RequireTier(tiers, InfiniteMapRewardType.Blueprint, config.blueprintWeight);
        return tiers;
    }

    private static void AddBlueprint(List<RewardTier> tiers, CraftContentDefinition item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Id) || item.Prefab == null) return;
        foreach (var tier in tiers)
            if (tier.settings.rarity == item.Rarity)
            {
                tier.blueprints.Add(item);
                return;
            }
    }

    private static void RequireTier(List<RewardTier> tiers, InfiniteMapRewardType type, float typeWeight)
    {
        if (typeWeight == 0f) return;
        foreach (var tier in tiers)
            if (tier.Weight(type) > 0d) return;
        throw new ArgumentException($"Enable at least one {type} rarity with eligible rewards.");
    }

    private static InfiniteMapReward SelectReward(InfiniteMapConfig config, List<RewardTier> tiers, double runBuffWeight,
        ref InfiniteRandomStream random)
    {
        double pick = random.Unit() * (config.resourceWeight + runBuffWeight + config.blueprintWeight);
        var type = pick < config.resourceWeight ? InfiniteMapRewardType.Resources
            : pick - config.resourceWeight < runBuffWeight ? InfiniteMapRewardType.RunBuff
            : InfiniteMapRewardType.Blueprint;

        double total = 0d;
        foreach (var tier in tiers) total += tier.Weight(type);
        pick = random.Unit() * total;
        RewardTier selected = null;
        foreach (var tier in tiers)
        {
            double weight = tier.Weight(type);
            if (weight <= 0d) continue;
            selected = tier;
            pick -= weight;
            if (pick < 0d) break;
        }

        var reward = new InfiniteMapReward { type = type, rarity = selected.settings.rarity };
        switch (type)
        {
            case InfiniteMapRewardType.Resources:
                reward.resources = SelectResources(selected.settings, ref random);
                break;
            case InfiniteMapRewardType.RunBuff:
                reward.runBuffId = selected.buffIds[(int)(random.Next() % (uint)selected.buffIds.Length)];
                break;
            case InfiniteMapRewardType.Blueprint:
                reward.blueprint = selected.blueprints[(int)(random.Next() % (uint)selected.blueprints.Count)];
                break;
        }
        return reward;
    }

    private static ResourceSaveData SelectResources(InfiniteMapRewardTier tier, ref InfiniteRandomStream random)
    {
        var resources = new ResourceSaveData
        {
            metal = PickAmount(tier.metal, ref random),
            gold = PickAmount(tier.gold, ref random),
            cores = PickAmount(tier.chips, ref random)
        };
        if ((resources.metal | resources.gold | resources.cores) == 0)
        {
            if (tier.metal.y > 0) resources.metal = 1;
            else if (tier.gold.y > 0) resources.gold = 1;
            else resources.cores = 1;
        }
        return resources;
    }

    private static int PickAmount(Vector2Int range, ref InfiniteRandomStream random) =>
        range.x + (int)(random.Next() % (ulong)((long)range.y - range.x + 1));
}
