using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class InfiniteNodeDistribution
{
    [Min(0), Tooltip("Interior gameplay layers start at 1 after Start. Zero is unrestricted.")]
    public int minimumLayer, maximumLayer;
    [Min(0), Tooltip("Zero is unrestricted.")]
    public int maximumConsecutive, minimumGap;
    [Tooltip("Interior gameplay layers. An empty list allows all layers.")]
    public int[] allowedLayers = Array.Empty<int>();
    public int[] blockedLayers = Array.Empty<int>();

    internal bool Allows(int layer) => (minimumLayer == 0 || layer >= minimumLayer)
        && (maximumLayer == 0 || layer <= maximumLayer)
        && (allowedLayers == null || allowedLayers.Length == 0 || Array.IndexOf(allowedLayers, layer) >= 0)
        && (blockedLayers == null || Array.IndexOf(blockedLayers, layer) < 0);

    internal bool IsValid(int layers) => minimumLayer >= 0 && maximumLayer >= 0 && minimumLayer <= layers && maximumLayer <= layers
        && (maximumLayer == 0 || minimumLayer <= maximumLayer) && maximumConsecutive >= 0 && minimumGap >= 0
        && (allowedLayers == null || Array.TrueForAll(allowedLayers, x => x >= 1 && x <= layers))
        && (blockedLayers == null || Array.TrueForAll(blockedLayers, x => x >= 1 && x <= layers));
}

[Serializable]
public sealed class InfiniteFixedNodeLayer
{
    [Min(1), Tooltip("Full graph index from 1, including Start or Finish according to From End.")]
    public int layer = 1;
    public bool fromEnd;
    public InfiniteMapNodeType[] allowedTypes = Array.Empty<InfiniteMapNodeType>();
    public bool allowNormalBattles = true, allowHardBattles = true;
    internal int Index(int count) => fromEnd ? count - layer : layer - 1;
    internal bool Allows(InfiniteMapNodeType type, bool hard) => Array.IndexOf(allowedTypes, type) >= 0
        && (type != InfiniteMapNodeType.Battle || (hard ? allowHardBattles : allowNormalBattles));
}

[Serializable]
public sealed class InfiniteMapConstraints
{
    public bool enabled;
    public InfiniteFixedNodeLayer[] fixedLayers = Array.Empty<InfiniteFixedNodeLayer>();
    public InfiniteNodeDistribution hardBattleDistribution = new();
    [Min(0)] public int hardBattleMinimum;
    [Min(0), Tooltip("Zero is unrestricted.")] public int hardBattleMaximum;
    public bool diversifyBranches = true;
    [Range(.01f, 1f)] public float repeatedSiblingMultiplier = .5f;

    internal bool Validate(InfiniteMapNodeRule[] rules, int layers, out string reason)
    {
        reason = "Invalid Hard Battle distribution, count bounds or branch diversity multiplier.";
        if (hardBattleMinimum < 0 || hardBattleMaximum < 0 || hardBattleMaximum > 0 && hardBattleMinimum > hardBattleMaximum
            || hardBattleDistribution?.IsValid(layers - 2) == false
            || !(repeatedSiblingMultiplier > 0f && repeatedSiblingMultiplier <= 1f)) return false;
        foreach (var rule in rules ?? Array.Empty<InfiniteMapNodeRule>())
            if (rule.distribution?.IsValid(layers - 2) == false)
            { reason = $"Invalid layer or sequence constraints for {rule.type}."; return false; }
        foreach (var layer in fixedLayers ?? Array.Empty<InfiniteFixedNodeLayer>())
        {
            reason = "A fixed layer needs a valid index and at least one valid node type.";
            if (layer == null || layer.layer < 1 || layer.layer > layers || layer.allowedTypes == null
                || layer.allowedTypes.Length == 0 || !Array.TrueForAll(layer.allowedTypes, t => Enum.IsDefined(typeof(InfiniteMapNodeType), t)))
                return false;
            if ((layer.Index(layers) == 0 || layer.Index(layers) == layers - 1) && !layer.Allows(InfiniteMapNodeType.Battle, false))
            { reason = "The start and finish are reserved for ordinary Battle nodes."; return false; }
        }
        reason = null;
        return true;
    }
}

internal sealed class InfiniteMapConstraintAssignment
{
    private const int AttemptLimit = 30000;
    private const int NoAncestor = int.MaxValue / 2;
    private readonly InfiniteMapGraph graph;
    private readonly InfiniteMapConstraints settings;
    private readonly InfiniteMapConfig config;
    private readonly bool[] reservedPortals;
    private readonly List<Choice> choices = new();
    private readonly List<Quota> quotas = new();
    private readonly List<int>[] parents;
    private readonly int[] selected;
    private readonly bool[] fixedLayer;
    private readonly bool[,] allowed;
    private int deepest;
    private string rejected;
    private InfiniteRandomStream random;

    private sealed class Quota
    {
        public InfiniteMapNodeType type;
        public bool hardOnly;
        public int min, max, used;
        public InfiniteNodeDistribution distribution;
        public int[] remaining, streak, distance;
        public bool Matches(Choice choice) => type == choice.type && (!hardOnly || choice.hard);
    }

    private readonly struct Choice
    {
        public readonly InfiniteMapNodeType type;
        public readonly bool hard;
        public readonly bool anomaly;
        public readonly double weight;
        public Choice(InfiniteMapNodeType type, bool hard, double weight, bool anomaly = false)
        { this.type = type; this.hard = hard; this.weight = weight; this.anomaly = anomaly; }
        public override string ToString() => (hard ? "Hard Battle" : type.ToString()) + (anomaly ? " (anomaly)" : "");
    }

    private InfiniteMapConstraintAssignment(InfiniteMapGraph graph, InfiniteMapConfig config, InfiniteEventCatalog events,
        IReadOnlyList<InfiniteEventUsage> history, bool collectDiagnostics = true,
        bool constrain = true, bool[] reservedPortals = null)
    {
        this.graph = graph;
        this.config = config;
        this.reservedPortals = reservedPortals;
        settings = constrain ? config.constraints : new InfiniteMapConstraints { diversifyBranches = false };
        int count = graph.nodes.Length;
        selected = new int[count];
        Array.Fill(selected, -1);
        parents = new List<int>[count];
        for (int i = 0; i < count; i++) parents[i] = new List<int>();
        foreach (var node in graph.nodes)
            foreach (int child in node.outgoingIds) parents[child].Add(node.id);
        fixedLayer = new bool[graph.layerCount];
        foreach (var layer in settings.fixedLayers ?? Array.Empty<InfiniteFixedNodeLayer>())
            fixedLayer[layer.Index(graph.layerCount)] = true;
        random = new InfiniteRandomStream(unchecked((uint)graph.seed) ^ 0x434F4E5354524149UL);

        var rules = new List<InfiniteMapNodeRule>(config.nodeTypes ?? Array.Empty<InfiniteMapNodeRule>());
        if (!config.portalEnabled) rules.RemoveAll(rule => rule.type == InfiniteMapNodeType.Portal);
        if (rules.Count == 0) rules.Add(new InfiniteMapNodeRule());
        if (!rules.Exists(rule => rule.type == InfiniteMapNodeType.Battle))
            rules.Add(new InfiniteMapNodeRule { weight = 0, maximum = 2 });
        rules.Sort((a, b) => a.type.CompareTo(b.type));
        foreach (var rule in rules)
        {
            int max = rule.maximum;
            if (rule.type == InfiniteMapNodeType.Event)
            {
                long capacity = 0;
                foreach (var item in events?.events ?? Array.Empty<InfiniteEventDefinition>())
                    if (item != null)
                    {
                        int remaining = InfiniteEventCatalog.Remaining(item, history);
                        capacity += remaining;
                        if (collectDiagnostics && remaining == 0) graph.eventDiagnostics.Add($"{item.id}: run occurrence limit reached.");
                    }
                max = (int)Math.Min(max, capacity);
            }
            if (max < rule.minimum)
                throw new ArgumentException($"{rule.type}: minimum {rule.minimum} exceeds available capacity {max} (including event occurrence limits).");
            AddQuota(rule.type, false, rule.minimum, max, constrain || rule.type == InfiniteMapNodeType.Portal ? rule.distribution : null);
            double weight = graph.generationParameters?.GetWeight(InfiniteSectorParameter.NodeWeight, rule.weight, type: rule.type) ?? rule.weight;
            choices.Add(new Choice(rule.type, false, rule.type == InfiniteMapNodeType.Battle ? weight * (1d - config.hardBattleChance) : weight));
            if (rule.type == InfiniteMapNodeType.Battle)
            {
                choices.Add(new Choice(rule.type, true, weight * config.hardBattleChance));
                if (reservedPortals != null && config.anomalyCatalog?.definitions?.Length > 0)
                {
                    choices.Add(new Choice(rule.type, false, weight * (1d - config.hardBattleChance), anomaly: true));
                    choices.Add(new Choice(rule.type, true, weight * config.hardBattleChance, anomaly: true));
                }
                AddQuota(rule.type, true, settings.hardBattleMinimum,
                    settings.hardBattleMaximum == 0 ? count : settings.hardBattleMaximum, settings.hardBattleDistribution);
            }
        }
        allowed = new bool[count, choices.Count];
        for (int i = 0; i < count; i++)
            for (int j = 0; j < choices.Count; j++) allowed[i, j] = AllowsLayer(i, choices[j]);
        long minimumTotal = 0, maximumTotal = 0;
        foreach (var quota in quotas)
        {
            if (quota.hardOnly) continue;
            minimumTotal += quota.min;
            maximumTotal += quota.max;
        }
        foreach (var quota in quotas)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                bool possible = false;
                for (int j = 0; j < choices.Count && !possible; j++)
                    possible = allowed[i, j] && quota.Matches(choices[j]);
                quota.remaining[i] = quota.remaining[i + 1] + (possible ? 1 : 0);
            }
            if (quota.remaining[0] < quota.min)
                throw new ArgumentException($"{Label(quota)}: minimum {quota.min}, only {quota.remaining[0]} layer-compatible positions.");
        }
        if (minimumTotal > count || maximumTotal < count)
            throw new ArgumentException($"Node count bounds cannot cover {count} nodes (combined minimum {minimumTotal}, maximum {maximumTotal}).");
    }

    private void AddQuota(InfiniteMapNodeType type, bool hardOnly, int min, int max, InfiniteNodeDistribution distribution)
    {
        int count = graph.nodes.Length;
        quotas.Add(new Quota { type = type, hardOnly = hardOnly, min = min, max = max,
            distribution = distribution ?? new(), remaining = new int[count + 1], streak = new int[count], distance = new int[count] });
    }

    private bool AllowsLayer(int index, Choice choice)
    {
        if (index == 0 || index == selected.Length - 1) return choice.type == InfiniteMapNodeType.Battle && !choice.hard && !choice.anomaly;
        if (choice.anomaly && (!graph.nodes[index].portalInfluenced || AnomalyChance(index) <= 0d
            || config.portalAnomalyBattleWeightMultiplier == 0f)) return false;
        if (reservedPortals != null && reservedPortals[index] != (choice.type == InfiniteMapNodeType.Portal)) return false;
        int layer = graph.nodes[index].layer;
        foreach (var rule in settings.fixedLayers ?? Array.Empty<InfiniteFixedNodeLayer>())
            if (rule.Index(graph.layerCount) == layer && !rule.Allows(choice.type, choice.hard)) return false;
        foreach (var quota in quotas)
            if (quota.Matches(choice) && (quota.max == 0 || !quota.distribution.Allows(layer))) return false;
        return true;
    }

    internal static void Assign(InfiniteMapGraph graph, InfiniteMapConfig config, InfiniteEventCatalog events,
        IReadOnlyList<InfiniteEventUsage> history, bool constrain, bool ignorePortalInfluence)
    {
        var fill = new InfiniteMapConstraintAssignment(graph, config, events, history, constrain: constrain);
        graph.constraintExclusions = new List<string>();
        fill.Search();
        var portals = Array.ConvertAll(fill.selected, choice => fill.choices[choice].type == InfiniteMapNodeType.Portal);
        if (Array.Exists(portals, value => value))
        {
            if (!ignorePortalInfluence) fill.MarkPortalAncestors(portals);
            // Reserve the portal locations before selecting the final types of their ancestors.
            int previousAttempts = graph.constraintAttempts;
            graph.constraintAttempts = 0;
            fill = new InfiniteMapConstraintAssignment(graph, config, events, history, collectDiagnostics: false,
                constrain: constrain, reservedPortals: portals);
            fill.Search();
            graph.constraintAttempts += previousAttempts;
        }
        var reserved = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var node in graph.nodes)
        {
            var choice = fill.choices[fill.selected[node.id]];
            node.type = choice.type;
            if (node.battle != null) node.battle.isHard = choice.hard;
            if (choice.type != InfiniteMapNodeType.Battle) node.battle = null;
            if (node.battle != null && node.portalInfluenced)
                node.portalAnomalyRoll = choice.anomaly ? 2 : 1;
            if (choice.type != InfiniteMapNodeType.Event) continue;
            if (events == null) throw new ArgumentException("Constrained Event nodes require an event catalog.");
            node.eventData = events.PickAvailable(graph.seed, node.id, graph.generationParameters, history, reserved)
                ?? throw new ArgumentException("Event occurrences were exhausted while assigning the constrained graph.");
            string id = node.eventData.eventId;
            reserved.TryGetValue(id, out int used);
            reserved[id] = used + 1;
        }
    }

    private void MarkPortalAncestors(bool[] portals)
    {
        var queue = new Queue<(int id, int depth)>();
        var seen = new bool[portals.Length];
        for (int id = 0; id < portals.Length; id++)
            if (portals[id]) { queue.Enqueue((id, 0)); seen[id] = true; }
        while (queue.Count > 0)
        {
            var (id, depth) = queue.Dequeue();
            if (depth >= config.portalInfluenceDepth) continue;
            foreach (int parent in parents[id])
            {
                if (seen[parent]) continue;
                seen[parent] = true;
                graph.nodes[parent].portalInfluenced = true;
                queue.Enqueue((parent, depth + 1));
            }
        }
    }

    internal static void Verify(InfiniteMapGraph graph, InfiniteMapConfig config, InfiniteEventCatalog events,
        IReadOnlyList<InfiniteEventUsage> history)
    {
        var fill = new InfiniteMapConstraintAssignment(graph, config, events, history, collectDiagnostics: false);
        var usage = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var node in graph.nodes)
        {
            int choice = fill.choices.FindIndex(c => c.type == node.type && c.hard == (node.battle?.isHard == true));
            string problem = choice < 0 ? "no configured type" : fill.Exclusion(node.id, choice);
            if (problem != null) throw new ArgumentException($"Layer {node.layer + 1}, node {node.id}: {problem}.");
            fill.SetChoice(node.id, choice);
            if (node.type != InfiniteMapNodeType.Event) continue;
            string id = node.eventData?.eventId;
            var definition = events?.Find(id);
            if (definition == null || InfiniteEventCatalog.Remaining(definition, history, usage) == 0)
                throw new ArgumentException($"Layer {node.layer + 1}, node {node.id}: exhausted or missing event '{id}'.");
            usage.TryGetValue(id, out int used);
            usage[id] = used + 1;
        }
    }

    private void Search()
    {
        var options = new int[selected.Length][];
        var next = new int[selected.Length];
        int index = 0;
        while (index >= 0 && index < selected.Length && graph.constraintAttempts < AttemptLimit)
        {
            options[index] ??= OrderedChoices(index);
            if (next[index] == options[index].Length)
            {
                options[index] = null;
                next[index] = 0;
                if (--index >= 0) SetChoice(index, -1);
                continue;
            }
            int choice = options[index][next[index]++];
            graph.constraintAttempts++;
            SetChoice(index, choice);
            index++;
        }
        if (index == selected.Length) return;
        throw new ArgumentException($"Node distribution failed after {graph.constraintAttempts} attempts (limit {AttemptLimit}). "
            + $"Layer {graph.nodes[deepest].layer + 1}, node {deepest}: {rejected ?? "search limit reached"}. "
            + "Check layer rules, quotas, event availability and sequence limits.");
    }

    private int[] OrderedChoices(int index)
    {
        var order = new List<(int choice, double priority)>();
        var exclusions = new List<string>();
        for (int j = 0; j < choices.Count; j++)
        {
            var choice = choices[j];
            string error = Exclusion(index, j);
            if (error != null) { AddExclusion($"{choice}: {error}"); continue; }
            double weight = choice.weight;
            if (choice.hard && graph.nodes[index].portalInfluenced)
                weight *= config.portalHardBattleWeightMultiplier;
            if (choice.type == InfiniteMapNodeType.Battle && graph.nodes[index].portalInfluenced)
            {
                double chance = AnomalyChance(index);
                weight *= choice.anomaly ? chance * config.portalAnomalyBattleWeightMultiplier : 1d - chance;
            }
            if (weight <= 0d)
            {
                bool required = index == 0 || index == selected.Length - 1 || reservedPortals?[index] == true || fixedLayer[graph.nodes[index].layer]
                    || quotas.Exists(q => q.Matches(choice) && q.used < q.min);
                if (!required || choice.anomaly) { AddExclusion($"{choice}: zero weight"); continue; }
            }
            int repeats = 0;
            if (settings.diversifyBranches)
                foreach (int parent in parents[index])
                    foreach (int sibling in graph.nodes[parent].outgoingIds)
                        if (sibling < index && selected[sibling] >= 0
                            && choices[selected[sibling]].type == choice.type && choices[selected[sibling]].hard == choice.hard) repeats++;
            double draw = -Math.Log(1d - random.Unit());
            double priority = weight > 0 ? Math.Log(Math.Max(double.Epsilon, draw)) - Math.Log(weight)
                - repeats * Math.Log(settings.repeatedSiblingMultiplier) : double.PositiveInfinity;
            order.Add((j, priority));
        }
        if (index >= deepest && exclusions.Count > 0)
        { deepest = index; rejected = string.Join("; ", exclusions); }
        order.Sort((a, b) => a.priority == b.priority ? a.choice.CompareTo(b.choice) : a.priority.CompareTo(b.priority));
        return order.ConvertAll(item => item.choice).ToArray();

        void AddExclusion(string message)
        {
            exclusions.Add(message);
            if (graph.constraintExclusions.Count < 32 && !graph.constraintExclusions.Contains(message))
                graph.constraintExclusions.Add(message);
        }
    }

    private double AnomalyChance(int index)
        => InfiniteMapGenerator.PortalAnomalyChance(config, graph, graph.nodes[index]);

    private string Exclusion(int index, int j)
    {
        if (!allowed[index, j]) return "layer or availability constraint";
        var choice = choices[j];
        foreach (var quota in quotas)
        {
            bool matches = quota.Matches(choice);
            int used = quota.used + (matches ? 1 : 0);
            if (used > quota.max) return $"{Label(quota)} maximum {quota.max}";
            if (used + quota.remaining[index + 1] < quota.min) return $"{Label(quota)} minimum {quota.min}";
            if (!matches) continue;
            foreach (int parent in parents[index])
            {
                if (quota.distribution.maximumConsecutive > 0 && quota.streak[parent] >= quota.distribution.maximumConsecutive)
                    return $"{Label(quota)} consecutive limit {quota.distribution.maximumConsecutive}";
                if (quota.distance[parent] < NoAncestor && quota.distance[parent] < quota.distribution.minimumGap)
                    return $"{Label(quota)} gap {quota.distribution.minimumGap}";
            }
        }
        return null;
    }

    private void SetChoice(int index, int choice)
    {
        foreach (var quota in quotas)
        {
            if (choice < 0)
            {
                if (quota.Matches(choices[selected[index]])) quota.used--;
                continue;
            }
            bool matches = quota.Matches(choices[choice]);
            int longest = 0, nearest = NoAncestor;
            foreach (int parent in parents[index])
            {
                longest = Math.Max(longest, quota.streak[parent]);
                nearest = Math.Min(nearest, quota.distance[parent]);
            }
            quota.streak[index] = matches ? longest + 1 : 0;
            quota.distance[index] = matches ? 0 : Math.Min(NoAncestor, nearest + 1);
            if (matches) quota.used++;
        }
        selected[index] = choice;
    }

    private static string Label(Quota quota) => quota.hardOnly ? "Hard Battle" : quota.type.ToString();
}
