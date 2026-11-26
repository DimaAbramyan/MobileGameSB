using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void LayeredMapConnectivity()
    {
        var config = ScriptableObject.CreateInstance<InfiniteMapConfig>();
        var nodes = new MapSample();
        var edges = new MapSample();
        var splits = new MapSample();
        var merges = new MapSample();
        var corridors = new MapSample();
        var histogram = new int[config.combatLayerCount + 1];
        var variety = new HashSet<string>();
        try
        {
            var originalRandom = UnityEngine.Random.state;
            for (int seed = 0; seed < 1000; seed++)
            {
                var graph = InfiniteMapGenerator.GenerateTopology(config, seed);
                var sample = VerifyRouteMap(config, graph);
                string json = JsonUtility.ToJson(graph);
                Check(json == JsonUtility.ToJson(InfiniteMapGenerator.GenerateTopology(config, seed)),
                    $"Map generation did not reproduce seed {seed}");
                Check(sample.Splits > 0 && sample.Merges > 0 && sample.Lane >= config.minimumIndependentLayers,
                    $"Standard seed {seed} lacks a split, merge or independent corridor");
                nodes.Add(graph.nodes.Length);
                edges.Add(sample.Edges);
                splits.Add(sample.Splits);
                merges.Add(sample.Merges);
                corridors.Add(sample.Lane);
                histogram[sample.Lane]++;
                variety.Add(string.Join("|", Array.ConvertAll(graph.nodes, node => $"{node.layer},{node.position}:{string.Join(",", node.outgoingIds)}")));
            }
            Check(UnityEngine.Random.state.Equals(originalRandom), "Map generation changed Unity Random");
            Check(variety.Count > 100, "Standard seeds have too little topology variety");
            Debug.Log($"Infinite Map 1000 seeds (min/mean/max) — nodes {nodes}, edges {edges}, splits {splits}, merges {merges}, independent layers {corridors}. Histogram (0..6): {string.Join(", ", histogram)}. Unique topologies: {variety.Count}.");
        }
        finally { UnityEngine.Object.DestroyImmediate(config); }
    }

    public static void LayeredMapConfigurations()
    {
        var config = ScriptableObject.CreateInstance<InfiniteMapConfig>();
        try
        {
            foreach (var (width, routes, combat) in new[] { (1, 7, 4), (2, 1, 5), (2, 5, 2), (4, 9, 12), (7, 5, 0), (12, 3, 20), (32, 32, 64) })
            {
                config.gridWidth = width;
                config.routeCount = routes;
                config.combatLayerCount = combat;
                config.minimumIndependentLayers = 0;
                foreach (int seed in new[] { -1, 53, int.MinValue, int.MaxValue })
                {
                    var graph = InfiniteMapGenerator.GenerateTopology(config, seed);
                    VerifyRouteMap(config, graph);
                    if (width == 1 || routes == 1)
                        Check(graph.nodes.Length == combat + 2, "A one-lane map should have one path");
                }
            }

            config.gridWidth = 6;
            config.routeCount = 6;
            config.combatLayerCount = 8;
            config.minimumIndependentLayers = 4;
            config.leftWeight = config.rightWeight = 0f;
            Check(InfiniteMapGenerator.GenerateTopology(config, 17).nodes.Length == 10,
                "Straight-only weights should produce one path after bounded retries");
            config.straightWeight = 0f;
            config.leftWeight = 1f;
            VerifyRouteMap(config, InfiniteMapGenerator.GenerateTopology(config, 17));
            config.leftWeight = 0f;
            Check(!config.TryValidateTopology(out _), "Reject empty movement weights");
            config.straightWeight = 1f;
            config.gridWidth = 0;
            Check(!config.TryValidateTopology(out _), "Reject empty grids");

            JsonUtility.FromJsonOverwrite("{\"layerCount\":11,\"minNodesPerLayer\":2}", config);
            Check(config.combatLayerCount == 9, "Legacy total layer count must migrate");

            var shipped = AssetDatabase.LoadAssetAtPath<InfiniteMapConfig>("Assets/Config/Infinite/InfiniteMap.asset");
            Check(shipped != null && shipped.gridWidth == 7 && shipped.routeCount == 5
                && shipped.combatLayerCount == 6, "Shipped config has the intended route defaults");
            VerifyRouteMap(shipped, InfiniteMapGenerator.Generate(shipped, shipped.previewSeed), populated: true);
        }
        finally { UnityEngine.Object.DestroyImmediate(config); }
    }

    public static void LayeredMapContentIsolation()
    {
        var config = ScriptableObject.CreateInstance<InfiniteMapConfig>();
        var catalog = ScriptableObject.CreateInstance<BattleAnomalyCatalog>();
        var anomaly = ScriptableObject.CreateInstance<BattleAnomalyDefinition>();
        try
        {
            anomaly.stableId = "test-ricochet";
            catalog.definitions = new[] { anomaly };
            config.anomalyCatalog = catalog;
            config.runBuffWeight = config.blueprintWeight = 0f;
            foreach (int seed in new[] { -10, 0, 53, int.MaxValue })
            {
                config.firstAnomalyChance = config.lastAnomalyChance = 0f;
                config.battleBudget = AnimationCurve.Constant(0f, 1f, 10f);
                config.budgetDeviation = Vector2.zero;
                config.rewardTiers[0].metal = new Vector2Int(15, 15);
                foreach (var tier in config.rewardTiers) tier.resourceWeight = tier == config.rewardTiers[0] ? 1f : 0f;
                var original = InfiniteMapGenerator.Generate(config, seed);
                Check(JsonUtility.ToJson(original) == JsonUtility.ToJson(InfiniteMapGenerator.Generate(config, seed)),
                    "Identical topology and content did not reproduce");

                config.firstAnomalyChance = config.lastAnomalyChance = 1f;
                config.battleBudget = AnimationCurve.Constant(0f, 1f, 50f);
                config.rewardTiers[0].metal = new Vector2Int(100, 100);
                var changed = InfiniteMapGenerator.Generate(config, seed);
                Check(original.nodes.Length == changed.nodes.Length, "Content settings changed the map size");
                for (int i = 0; i < original.nodes.Length; i++)
                {
                    var a = original.nodes[i];
                    var b = changed.nodes[i];
                    Check(a.id == b.id && a.layer == b.layer && a.position == b.position && a.battleSeed == b.battleSeed
                        && string.Join(",", a.outgoingIds) == string.Join(",", b.outgoingIds),
                        "Content settings changed topology or battle seed");
                    if (i == 0 || i == original.nodes.Length - 1) continue;
                    Check(a.battleBudget == 10f && b.battleBudget == 50f
                        && a.reward.resources.metal == 15 && b.reward.resources.metal == 100
                        && a.anomalyPlan == null && b.anomalyPlan.entries[0].id == anomaly.stableId,
                        "Content variation did not reach combat nodes");
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(anomaly);
            UnityEngine.Object.DestroyImmediate(catalog);
            UnityEngine.Object.DestroyImmediate(config);
        }
    }

    private static (int Edges, int Splits, int Merges, int Lane) VerifyRouteMap(InfiniteMapConfig config,
        InfiniteMapGraph graph, bool populated = false)
    {
        int last = graph.layerCount - 1, count = graph.nodes.Length;
        Check(graph.layerCount == config.combatLayerCount + 2, "Incorrect number of battle layers");
        var rows = new List<InfiniteMapNode>[graph.layerCount];
        for (int layer = 0; layer <= last; layer++) rows[layer] = new();
        var indegree = new int[count];
        var parent = new int[count];
        var shortest = new int[count];
        var longest = new int[count];
        Array.Fill(shortest, int.MaxValue);
        shortest[0] = 0;
        int edges = 0, splits = 0;
        foreach (var node in graph.nodes)
        {
            var row = rows[node.layer];
            Check(node.position >= 0 && node.position < config.gridWidth
                && (row.Count == 0 || row[^1].position < node.position), "Invalid or repeated logical cell");
            Check(node.id >= 0 && node.id < count && ReferenceEquals(graph.nodes[node.id], node)
                && shortest[node.id] == node.layer && longest[node.id] == node.layer, "ID, reachability or path length");
            Check(node.state == (node.id == 0 ? InfiniteMapNodeState.Available : InfiniteMapNodeState.Unavailable), "Initial state");
            row.Add(node);
            if (!populated) Check(node.reward == null && node.anomalyPlan == null && node.difficulty == null, "Empty topology");
            int degree = node.outgoingIds.Length;
            Check(node.layer == last ? degree == 0 : degree is >= 1 and <= 3, "Invalid degree");
            splits += degree > 1 ? 1 : 0;
            edges += degree;
            int previousTarget = -1;
            foreach (int targetId in node.outgoingIds)
            {
                var target = graph.nodes[targetId];
                Check(targetId > node.id && targetId > previousTarget && target.layer == node.layer + 1
                    && Math.Abs(target.position - node.position) <= 1, "Duplicate, backward or nonadjacent edge");
                previousTarget = targetId;
                indegree[targetId]++;
                parent[targetId] = node.id;
                shortest[targetId] = Math.Min(shortest[targetId], shortest[node.id] + 1);
                longest[targetId] = Math.Max(longest[targetId], longest[node.id] + 1);
            }
        }
        Check(rows[0].Count == 1 && rows[last].Count == 1 && graph.nodes[^1].layer == last, "Endpoints");
        var finishReachable = new bool[count];
        finishReachable[^1] = true;
        for (int id = count - 2; id >= 0; id--)
        {
            foreach (int targetId in graph.nodes[id].outgoingIds) finishReachable[id] |= finishReachable[targetId];
            Check(finishReachable[id], "Node cannot reach Finish");
        }

        int merges = 0, best = 0;
        var lanes = new int[count];
        foreach (var row in rows)
        {
            Check(row.Count > 0 && row.Count <= config.routeCount, "Each cell must be used by a route");
            int furthestPreviousSourceTarget = -1;
            foreach (var node in row)
            {
                if (node.outgoingIds.Length > 0)
                {
                    int firstTarget = graph.nodes[node.outgoingIds[0]].position;
                    Check(firstTarget >= furthestPreviousSourceTarget, "Crossing edges");
                    furthestPreviousSourceTarget = graph.nodes[node.outgoingIds[^1]].position;
                }
                if (indegree[node.id] > 1) merges++;
                if (row.Count > 1 && indegree[node.id] == 1 && node.outgoingIds.Length == 1)
                    best = Math.Max(best, lanes[node.id] = lanes[parent[node.id]] + 1);
            }
        }
        return (edges, splits, merges, best);
    }

    private sealed class MapSample
    {
        private int minimum = int.MaxValue, maximum, total;
        public void Add(int value)
        {
            minimum = Math.Min(minimum, value);
            maximum = Math.Max(maximum, value);
            total += value;
        }
        public override string ToString() => FormattableString.Invariant($"{minimum}/{total / 1000.0:F2}/{maximum}");
    }
}
