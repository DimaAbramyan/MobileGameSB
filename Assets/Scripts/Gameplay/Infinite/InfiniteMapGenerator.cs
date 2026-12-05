using System;
using System.Collections.Generic;

public static class InfiniteMapGenerator
{
    private const int MaximumAttempts = 64;
    private const int Left = 1, Straight = 2, Right = 4;

    public static InfiniteMapGraph Generate(InfiniteMapConfig config, int seed) => Generate(config, seed, null, null);

    public static InfiniteMapGraph Generate(InfiniteMapConfig config, int seed, ActiveAbility first, ActiveAbility second)
        => Generate(config, seed, first, second, null);

    public static InfiniteMapGraph Generate(InfiniteMapConfig config, int seed, ActiveAbility first, ActiveAbility second,
        RunBuffState runBuffs, bool hasLaserWeapon = false, InfiniteSectorGenerationParameters parameters = null,
        InfiniteEventCatalog events = null, IReadOnlyList<InfiniteEventUsage> eventHistory = null, bool ignoreConstraints = false,
        bool ignorePortalInfluence = false)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        if (!config.TryValidate(out string reason, ignoreConstraints)) throw new ArgumentException(reason, nameof(config));
        var graph = GenerateTopology(config, seed, events, parameters, eventHistory, ignoreConstraints, ignorePortalInfluence);
        if (config.combatLayerCount > 0) InfiniteMapContentGenerator.Populate(graph, config, first, second, runBuffs, hasLaserWeapon);
        return graph;
    }

    public static InfiniteMapGraph GenerateTopology(InfiniteMapConfig config, int seed, InfiniteEventCatalog events = null,
        InfiniteSectorGenerationParameters parameters = null, IReadOnlyList<InfiniteEventUsage> eventHistory = null, bool ignoreConstraints = false,
        bool ignorePortalInfluence = false)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        if (!config.TryValidateTopology(out string reason, ignoreConstraints)) throw new ArgumentException(reason, nameof(config));

        var topology = new InfiniteRandomStream(unchecked((uint)seed) ^ 0x4D4150544F504F4CUL);
        var battles = new InfiniteRandomStream(unchecked((uint)seed) ^ 0x4D4150424154544CUL);
        int width = config.gridWidth, layers = config.TotalLayers;
        int center = (width - 1) / 2;
        int target = Math.Min(config.minimumIndependentLayers, config.combatLayerCount);
        if (config.routeCount == 1 || width == 1) target = 0;

        var grid = new byte[layers, width];
        var best = new byte[layers, width];
        var reachable = new bool[layers, width];
        var laneLengths = new int[layers, width];
        int bestLength = -1;
        for (int attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            Array.Clear(grid, 0, grid.Length);
            for (int route = 0; route < config.routeCount; route++)
                TraceRoute(grid, reachable, center, config, ref topology);

            int length = target == 0 ? 0 : LongestLane(grid, laneLengths);
            if (length > bestLength)
            {
                (best, grid) = (grid, best);
                bestLength = length;
            }
            if (bestLength >= target) break;
        }
        var graph = BuildGraph(best, center, seed, ref battles);
        graph.generationParameters = parameters;
        var catalog = events ?? config.infiniteMode?.eventCatalog;
        bool constrain = !ignoreConstraints && config.constraints?.enabled == true;
        bool portal = config.portalEnabled && Array.Exists(config.nodeTypes ?? Array.Empty<InfiniteMapNodeRule>(),
            rule => rule.type == InfiniteMapNodeType.Portal && (rule.Enabled || constrain && rule.maximum > 0));
        if (constrain || portal)
            InfiniteMapConstraintAssignment.Assign(graph, config, catalog, eventHistory, constrain, ignorePortalInfluence);
        else
            AssignNodeTypes(graph, config.portalEnabled || config.nodeTypes == null ? config.nodeTypes
                : Array.FindAll(config.nodeTypes, rule => rule.type != InfiniteMapNodeType.Portal), catalog, eventHistory);
        if (!constrain && !portal && config.hardBattleChance > 0f)
            foreach (var node in graph.nodes)
            {
                if (node.battle == null) continue;
                var difficulty = new InfiniteRandomStream(unchecked((uint)node.battleSeed ^ 0x4841524442415454UL));
                node.battle.isHard = difficulty.Unit() < config.hardBattleChance;
            }
        return graph;
    }

    public static double PortalAnomalyChance(InfiniteMapConfig config, InfiniteMapGraph graph, InfiniteMapNode node)
    {
        if (config.anomalyCatalog?.definitions?.Length is not > 0 || node.layer == 0 || node.layer == graph.layerCount - 1)
            return 0d;
        float progress = (node.layer - 1f) / Math.Max(1, graph.layerCount - 3);
        int max = UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Lerp(config.firstAnomalyCount.y, config.lastAnomalyCount.y, progress));
        return max > 0 ? UnityEngine.Mathf.Lerp(config.firstAnomalyChance, config.lastAnomalyChance, progress) : 0d;
    }

    public static bool VerifyConstraints(InfiniteMapGraph graph, InfiniteMapConfig config,
        IReadOnlyList<InfiniteEventUsage> history, out string reason)
    {
        if (!config.TryValidateTopology(out reason)) return false;
        if (config.constraints?.enabled != true)
        { reason = "Node constraints are disabled in this configuration."; return false; }
        try { InfiniteMapConstraintAssignment.Verify(graph, config, config.infiniteMode?.eventCatalog, history); }
        catch (ArgumentException error) { reason = error.Message; return false; }
        reason = "The generated graph satisfies the configured strict constraints.";
        return true;
    }

    private static void TraceRoute(byte[,] edges, bool[,] reachable, int center,
        InfiniteMapConfig config, ref InfiniteRandomStream random)
    {
        int last = edges.GetLength(0) - 1, width = edges.GetLength(1);
        reachable[last, center] = true;
        // Only choose steps from which the finish is still reachable without crossing.
        for (int layer = last - 1; layer >= 0; layer--)
        for (int column = 0; column < width; column++)
            reachable[layer, column] = LegalMoves(edges, reachable, layer, column, width) != 0;

        int position = center;
        for (int layer = 0; layer < last; layer++)
        {
            int moves = LegalMoves(edges, reachable, layer, position, width);
            int direction = PickMove(moves, config, ref random);
            edges[layer, position] |= (byte)(MoveBit(direction));
            position += direction;
        }
    }

    private static int LegalMoves(byte[,] edges, bool[,] reachable, int layer, int column, int width)
    {
        int next = layer + 1;
        int moves = reachable[next, column] ? Straight : 0;
        // Adjacent diagonal swaps are the only possible crossings with unit steps.
        if (column > 0 && reachable[next, column - 1] && (edges[layer, column - 1] & Right) == 0)
            moves |= Left;
        if (column + 1 < width && reachable[next, column + 1] && (edges[layer, column + 1] & Left) == 0)
            moves |= Right;
        return moves;
    }

    private static int PickMove(int moves, InfiniteMapConfig config, ref InfiniteRandomStream random)
    {
        if (moves == 0) throw new InvalidOperationException("Route lost its path to Finish.");
        double left = (moves & Left) != 0 ? config.leftWeight : 0d;
        double straight = (moves & Straight) != 0 ? config.straightWeight : 0d;
        double right = (moves & Right) != 0 ? config.rightWeight : 0d;
        if (left + straight + right == 0d)
        {
            left = (moves & Left) != 0 ? 1d : 0d;
            straight = (moves & Straight) != 0 ? 1d : 0d;
            right = (moves & Right) != 0 ? 1d : 0d;
        }
        double roll = random.Unit() * (left + straight + right);
        return roll < left ? -1 : roll < left + straight ? 0 : 1;
    }

    private static int LongestLane(byte[,] edges, int[,] lengths)
    {
        Array.Clear(lengths, 0, lengths.Length);
        int longest = 0, width = edges.GetLength(1);
        for (int layer = 1; layer < edges.GetLength(0) - 1; layer++)
        {
            int occupied = 0;
            for (int column = 0; column < width; column++)
                if (edges[layer, column] != 0) occupied++;
            if (occupied < 2) continue;
            for (int column = 0; column < width; column++)
            {
                if (edges[layer, column] is not (Left or Straight or Right)) continue;
                int previous = layer - 1, count = 0, source = column;
                for (int offset = -1; offset <= 1; offset++)
                {
                    int neighbor = column + offset;
                    if ((uint)neighbor >= (uint)width
                        || (edges[previous, neighbor] & MoveBit(-offset)) == 0) continue;
                    source = neighbor;
                    count++;
                }
                if (count != 1) continue;
                int length = lengths[layer, column] = lengths[previous, source] + 1;
                longest = Math.Max(longest, length);
            }
        }
        return longest;
    }

    private static InfiniteMapGraph BuildGraph(byte[,] edges, int center, int seed, ref InfiniteRandomStream battles)
    {
        int layers = edges.GetLength(0), width = edges.GetLength(1);
        var ids = new int[layers, width];
        int count = 0;
        for (int layer = 0; layer < layers - 1; layer++)
        for (int column = 0; column < width; column++)
            if (edges[layer, column] != 0) ids[layer, column] = count++;
        ids[layers - 1, center] = count++;

        var nodes = new InfiniteMapNode[count];
        for (int layer = 0; layer < layers; layer++)
        for (int column = 0; column < width; column++)
        {
            int moves = edges[layer, column];
            bool finish = layer == layers - 1 && column == center;
            if (moves == 0 && !finish) continue;
            int id = ids[layer, column];
            var outgoing = finish ? Array.Empty<int>() : new int[(moves & 1) + ((moves >> 1) & 1) + (moves >> 2)];
            int next = 0;
            for (int direction = -1; direction <= 1; direction++)
                if ((moves & MoveBit(direction)) != 0)
                    outgoing[next++] = ids[layer + 1, column + direction];
            nodes[id] = new InfiniteMapNode
            {
                id = id, layer = layer, position = column, outgoingIds = outgoing,
                battle = new InfiniteMapBattleData { seed = unchecked((int)battles.Next()) },
                state = id == 0 ? InfiniteMapNodeState.Available : InfiniteMapNodeState.Unavailable
            };
        }
        return new InfiniteMapGraph { seed = seed, layerCount = layers, nodes = nodes };
    }

    private static void AssignNodeTypes(InfiniteMapGraph graph, InfiniteMapNodeRule[] configured, InfiniteEventCatalog events,
        IReadOnlyList<InfiniteEventUsage> eventHistory)
    {
        int count = graph.nodes.Length - 2; // Start and Finish retain their existing role.
        if (configured == null || configured.Length == 0) return;
        var rules = Array.FindAll(configured, rule => rule.Enabled);
        Array.Sort(rules, (left, right) => left.type.CompareTo(right.type));
        long minimum = 0, maximum = 0;
        foreach (var rule in rules)
        {
            minimum += rule.minimum;
            maximum += rule.maximum;
        }
        if (minimum > count || maximum < count)
            throw new ArgumentException($"Node type limits cannot fill the {count} interior nodes for seed {graph.seed}.");
        if (count == 0) return;
        var limits = Array.ConvertAll(rules, rule => (min: rule.minimum, max: rule.maximum));
        int eventRule = Array.FindIndex(rules, rule => rule.type == InfiniteMapNodeType.Event);
        var reserved = new Dictionary<string, int>(StringComparer.Ordinal);
        if (eventRule >= 0 && events != null)
        {
            long capacity = 0;
            foreach (var item in events.events ?? Array.Empty<InfiniteEventDefinition>())
            {
                if (item == null) continue;
                int remaining = InfiniteEventCatalog.Remaining(item, eventHistory);
                capacity += remaining;
                if (remaining == 0) graph.eventDiagnostics.Add($"{item.id}: run occurrence limit reached.");
            }
            var old = limits[eventRule];
            int allowed = (int)Math.Min(old.max, capacity);
            int required = Math.Min(old.min, allowed);
            if (required != old.min)
                graph.eventDiagnostics.Add($"Required Event nodes reduced from {old.min} to {required}: insufficient event occurrences.");
            limits[eventRule] = (required, allowed);
            minimum -= old.min - required;
            maximum -= old.max - allowed;
            if (maximum < count)
            {
                int shortage = (int)(count - maximum);
                int battleRule = Array.FindIndex(rules, rule => rule.type == InfiniteMapNodeType.Battle);
                if (battleRule < 0)
                {
                    battleRule = rules.Length;
                    Array.Resize(ref rules, battleRule + 1);
                    Array.Resize(ref limits, battleRule + 1);
                    rules[battleRule] = new InfiniteMapNodeRule { type = InfiniteMapNodeType.Battle };
                }
                limits[battleRule].max += shortage;
                graph.eventDiagnostics.Add($"{shortage} node(s) need Battle fallback: eligible types cannot fill the sector within their limits.");
            }
        }

        var random = new InfiniteRandomStream(unchecked((uint)graph.seed) ^ 0x4D41505459504553UL);
        var ids = new int[count];
        for (int i = 0; i < count; i++) ids[i] = i + 1;
        for (int i = count - 1; i > 0; i--)
        {
            int swap = (int)(random.Next() % (ulong)(i + 1));
            (ids[i], ids[swap]) = (ids[swap], ids[i]);
        }

        var assigned = new int[rules.Length];
        var parameters = graph.generationParameters;
        var weights = Array.ConvertAll(rules, rule =>
            parameters?.GetWeight(InfiniteSectorParameter.NodeWeight, rule.weight, type: rule.type) ?? rule.weight);
        for (int i = 0; i < count; i++)
        {
            bool mustMeetMinimum = count - i == minimum;
            double total = 0d;
            for (int j = 0; j < rules.Length; j++)
                if (CanAssign(j)) total += weights[j];
            bool useOriginal = total == 0d;
            if (useOriginal)
            {
                parameters?.ReportOnce("Node weights exhausted under the current minimum/maximum limits; original eligible weights used.");
                for (int j = 0; j < rules.Length; j++)
                    if (CanAssign(j)) total += rules[j].weight;
            }
            double roll = random.Unit() * total;
            int selected = -1;
            for (int j = 0; j < rules.Length; j++)
            {
                if (!CanAssign(j) || !useOriginal && weights[j] == 0d) continue;
                selected = j;
                roll -= useOriginal ? rules[j].weight : weights[j];
                if (roll < 0d) break;
            }

            var rule = rules[selected];
            if (assigned[selected]++ < limits[selected].min) minimum--;
            var node = graph.nodes[ids[i]];
            node.type = rule.type;
            if (node.type != InfiniteMapNodeType.Battle) node.battle = null;
            if (node.type == InfiniteMapNodeType.Event)
            {
                node.eventData = events != null ? events.PickAvailable(graph.seed, node.id, parameters, eventHistory, reserved)
                    : new InfiniteMapEventData { eventId = string.IsNullOrWhiteSpace(rule.eventId) ? "event.pending" : rule.eventId.Trim() };
                if (events != null)
                {
                    string id = node.eventData.eventId;
                    reserved.TryGetValue(id, out int held);
                    reserved[id] = held + 1;
                    if (InfiniteEventCatalog.Remaining(events.Find(id), eventHistory, reserved) == 0)
                        graph.eventDiagnostics.Add($"{id}: remaining occurrences reserved on this map.");
                }
            }

            bool CanAssign(int j) => assigned[j] < (mustMeetMinimum ? limits[j].min : limits[j].max);
        }
    }

    private static int MoveBit(int direction) => 1 << (direction + 1);
}
