using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void PortalCheckpoint()
    {
        using var scene = new GrazingPreview();
        foreach (bool teleport in new[] { false, true })
        {
            using var f = new Fixture(scene.Create);
            var map = f.Asset<InfiniteMapConfig>();
            map.gridWidth = map.routeCount = 1;
            map.combatLayerCount = 4;
            map.constraints.enabled = true;
            map.constraints.fixedLayers = new[] { new InfiniteFixedNodeLayer
                { layer = 4, allowedTypes = new[] { InfiniteMapNodeType.Portal } } };
            map.nodeTypes = new[] { new InfiniteMapNodeRule(), new InfiniteMapNodeRule
            { type = InfiniteMapNodeType.Portal, minimum = 1, maximum = 1 } };
            f.config.sectorConfigurations = new[] { map };
            f.Start();
            for (int id = 0; id < 3; id++)
            {
                if (id > 0) Check(f.run.TrySelectRouteNode(id, out _), "Could not reach the portal");
                Check(f.checkpoint.Capture(f.Snapshot()), "Initial battle checkpoint failed");
                for (int i = 0; i < f.run.Current.level.waves.Count; i++)
                    Check(f.run.TryCompleteWave(id + 1, i), "Completing the battle failed");
                f.run.EnterBetweenLevels();
                Check(f.checkpoint.Capture(f.Snapshot()), "Could not save the route");
            }
            Check(Commit("Enter", 3) && Commit("Activate", -1) && Commit("Select", 4), "Could not checkpoint destination selection");
            var pending = f.checkpoint.Read();
            Check(pending.infinite.sector.portalTarget == 5 && pending.infinite.sector.nodes[3].state == InfiniteMapNodeState.Current,
                "The pending confirmation was lost");
            Check(Commit("Cancel", -1) && !f.run.Current.sector.portalSelecting
                && f.run.Current.sector.nodes[3].state == InfiniteMapNodeState.Current, "Cancel consumed the portal");
            if (teleport)
                Check(Commit("Activate", -1) && Commit("Select", 4) && Commit("Confirm", 4), "Teleport failed");
            else Check(Commit("Skip", -1), "Could not pass the portal");
            var saved = f.checkpoint.Read().infinite;
            Check(saved.sector.nodes[3].state == InfiniteMapNodeState.Completed && saved.sector.nodes[4].state == InfiniteMapNodeState.Available
                && saved.sector.pendingArrival == (teleport ? 5 : 0) && !Commit("Enter", 3), "Portal replay or lost destination");
            Check(f.run.TrySelectRouteNode(4, out _) && f.run.Current.sector.pendingArrival == 0,
                "The destination did not dispatch to the existing battle path");

            bool Commit(string name, int target)
            {
                var method = typeof(WaveCheckpointService).GetMethod("TryCommitPortal", Fields);
                var command = Enum.Parse(method.GetParameters()[2].ParameterType, name);
                var args = new object[] { "isolated-run", f.run.Current, command, target, null, null };
                return (bool)method.Invoke(f.checkpoint, args) && f.run.TryRestore(f.checkpoint.Read().infinite, out _);
            }
        }
    }

    public static void PortalInfluenceAndNavigation()
    {
        using var f = new Fixture();
        var map = f.Asset<InfiniteMapConfig>();
        map.hardBattleChance = .35f;
        map.constraints.enabled = true;
        map.constraints.hardBattleDistribution.maximumConsecutive = 1;
        map.nodeTypes = new[] { new InfiniteMapNodeRule(), new InfiniteMapNodeRule
        {
            type = InfiniteMapNodeType.Portal, minimum = 1, maximum = 1,
            distribution = new InfiniteNodeDistribution { minimumLayer = 3 }
        } };
        foreach (int depth in new[] { 1, 2 })
        {
            map.portalInfluenceDepth = depth;
            var graph = InfiniteMapGenerator.GenerateTopology(map, 53);
            var comparison = InfiniteMapGenerator.GenerateTopology(map, 53, ignorePortalInfluence: true);
            int portal = Array.FindIndex(graph.nodes, node => node.type == InfiniteMapNodeType.Portal);
            Check(portal > 0 && graph.nodes[portal].layer >= 3 && comparison.nodes[portal].type == InfiniteMapNodeType.Portal
                && Array.FindAll(graph.nodes, node => node.type == InfiniteMapNodeType.Portal).Length == 1, "Portal location changed");
            Check(InfiniteMapGenerator.VerifyConstraints(graph, map, null, out var reason), reason);
            var frontier = new HashSet<int> { portal };
            var expected = new HashSet<int>();
            for (int i = 0; i < depth; i++)
            {
                var previous = new HashSet<int>();
                foreach (var node in graph.nodes)
                    if (Array.Exists(node.outgoingIds, frontier.Contains)) previous.Add(node.id);
                expected.UnionWith(previous);
                frontier = previous;
            }
            Check(Array.TrueForAll(graph.nodes, node => node.portalInfluenced == expected.Contains(node.id))
                && !Array.Exists(comparison.nodes, node => node.portalInfluenced), "Portal did not follow only incoming edges");
            Check(JsonUtility.ToJson(graph) == JsonUtility.ToJson(InfiniteMapGenerator.GenerateTopology(map, 53)),
                "Portal generation was nondeterministic");
        }
        map.portalEnabled = false;
        Check(!Array.Exists(InfiniteMapGenerator.GenerateTopology(map, 53).nodes, node => node.type == InfiniteMapNodeType.Portal),
            "Disabling portals did not exclude them");

        var route = new InfiniteMapGraph { layerCount = 6, sectorIndex = 1, nodes = new[] {
            Node(0,0,0,1,2), Node(1,1,0,3,4), Node(2,1,1,4), Node(3,2,0,5), Node(4,2,1,5,6),
            Node(5,3,0,7), Node(6,3,1,7), Node(7,4,0,8), Node(8,5,0)
        } };
        route.nodes[5].type = InfiniteMapNodeType.Portal;
        route.nodes[5].battle = null;
        route.nodes[0].state = InfiniteMapNodeState.Available;
        var begin = typeof(InfiniteMapGraph).GetMethod("BeginVisit", Fields);
        var complete = typeof(InfiniteMapGraph).GetMethod("CompleteVisit", Fields);
        var valid = typeof(InfiniteMapGraph).GetMethod("IsValid", Fields);
        var transit = typeof(InfiniteMapGraph).GetMethod("TryTransit", Fields);
        foreach (int id in new[] { 0, 1, 3 })
        {
            begin.Invoke(route, new object[] { route.nodes[id] });
            complete.Invoke(route, null);
        }
        begin.Invoke(route, new object[] { route.nodes[5] });
        Check(route.CanTeleportTo(2) && route.CanTeleportTo(6) && route.CanTeleportTo(7)
            && !route.CanTeleportTo(0) && !route.CanTeleportTo(8), "Destination eligibility was incorrect");
        Check(route.TryTeleport(2), "Backward teleport was rejected");
        var restored = JsonUtility.FromJson<InfiniteMapGraph>(JsonUtility.ToJson(route));
        Check((bool)valid.Invoke(restored, new object[] { false, -1 }) && restored.pendingArrival == 3,
            "A confirmed arrival did not survive round-trip");
        foreach (int id in new[] { 2, 4 })
        {
            begin.Invoke(restored, new object[] { restored.nodes[id] });
            complete.Invoke(restored, null);
        }
        Check((bool)transit.Invoke(restored, new object[] { 5 }) && restored.nodes[5].state == InfiniteMapNodeState.Completed
            && restored.nodes[7].state == InfiniteMapNodeState.Available && !restored.TryTeleport(6),
            "A completed portal could not be crossed or could be activated again");
        foreach (int id in new[] { 7, 8 })
        {
            begin.Invoke(restored, new object[] { restored.nodes[id] });
            complete.Invoke(restored, null);
        }
        Check((bool)valid.Invoke(restored, new object[] { false, -1 }) && restored.nodes[^1].state == InfiniteMapNodeState.Completed,
            "Teleport prevented normal sector completion");

        static InfiniteMapNode Node(int id, int layer, int position, params int[] outgoing) =>
            new() { id = id, layer = layer, position = position, outgoingIds = outgoing, battle = new InfiniteMapBattleData() };
    }

    public static void MerchantCheckpoint()
    {
        using var scene = new GrazingPreview();
        using var f = new Fixture(scene.Create);
        var map = f.Asset<InfiniteMapConfig>();
        map.routeCount = 1;
        map.combatLayerCount = 1;
        map.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Merchant } };
        f.config.sectorConfigurations = new[] { map };
        f.Start();
        Check(f.checkpoint.Capture(f.Snapshot()), "Initial battle checkpoint failed");
        for (int i = 0; i < f.run.Current.level.waves.Count; i++)
            Check(f.run.TryCompleteWave(1, i), "Completing the initial battle failed");
        f.run.EnterBetweenLevels();
        Check(f.checkpoint.Capture(f.Snapshot()), "Could not save the route");
        string resources = JsonUtility.ToJson(f.saves.ReadProgression().resources);
        string player = JsonUtility.ToJson(f.checkpoint.Read().player);
        Check(Commit(f.checkpoint, f.run, false), "Could not save the merchant visit");
        Check(!Commit(f.checkpoint, f.run, false), "An already opened merchant was entered again");

        var saves = new SaveManager(f.root);
        var restored = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
        using var recovery = f.CreateCheckpoint(saves, new PlayerResourceWallet(f.resources, saves), restored, new TeamSave());
        Check(recovery.TryPrepareContinue(), "Could not restore a saved merchant visit");
        var state = restored.Current;
        Check(state.phase == InfiniteRunPhase.BetweenLevels && state.sector.nodes[1].state == InfiniteMapNodeState.Current
            && state.sector.nodes[2].state == InfiniteMapNodeState.Unavailable && state.activeEvent == null,
            "The saved visit was not held open");
        Check(Commit(recovery, restored, true), "Could not complete the merchant visit");
        Check(!Commit(recovery, restored, true), "Merchant completion was repeated");
        var saved = recovery.Read();
        Check(saved.infinite.sector.nodes[1].state == InfiniteMapNodeState.Completed
            && saved.infinite.sector.nodes[2].state == InfiniteMapNodeState.Available && saved.infinite.currentLevelIndex == 1
            && JsonUtility.ToJson(saved.player) == player && JsonUtility.ToJson(saves.ReadProgression().resources) == resources,
            "Merchant completion changed resources, ship state or the battle counter");

        static bool Commit(WaveCheckpointService checkpoints, InfiniteRunService run, bool complete)
        {
            var args = new object[] { "isolated-run", run.Current, 1, complete, null };
            return (bool)typeof(WaveCheckpointService).GetMethod("TryCommitMerchant", Fields).Invoke(checkpoints, args);
        }
    }

    public static void NodeDistributionConstraints()
    {
        using var f = new Fixture();
        var map = f.Asset<InfiniteMapConfig>();
        map.hardBattleChance = .9f;
        var merchant = new InfiniteMapNodeRule { type = InfiniteMapNodeType.Merchant, minimum = 1, maximum = 3, weight = 8,
            distribution = new InfiniteNodeDistribution { minimumLayer = 3, maximumLayer = 6, maximumConsecutive = 1, minimumGap = 2 } };
        map.nodeTypes = new[] { new InfiniteMapNodeRule(), merchant };
        map.constraints.enabled = true;
        map.constraints.fixedLayers = new[] {
            new InfiniteFixedNodeLayer { layer = 2, allowedTypes = new[] { InfiniteMapNodeType.Battle }, allowHardBattles = false },
            new InfiniteFixedNodeLayer { layer = 2, fromEnd = true, allowedTypes = new[] { InfiniteMapNodeType.Battle } }
        };
        map.constraints.hardBattleDistribution = new InfiniteNodeDistribution { minimumLayer = 3, maximumConsecutive = 1 };
        for (int seed = 0; seed < 8; seed++)
        {
            var graph = InfiniteMapGenerator.GenerateTopology(map, seed);
            Check(InfiniteMapGenerator.VerifyConstraints(graph, map, null, out var reason), reason);
            Check(Array.TrueForAll(graph.nodes, node => node.layer != 1
                || node.type == InfiniteMapNodeType.Battle && node.battle.isHard == false), "Fixed first playing layer was ignored");
            foreach (var node in graph.nodes)
                foreach (int child in node.outgoingIds)
                {
                    if (node.battle?.isHard == true)
                        Check(graph.nodes[child].battle?.isHard != true, "Consecutive hard battles on an alternate path");
                    if (node.type != InfiniteMapNodeType.Merchant) continue;
                    Check(graph.nodes[child].type != InfiniteMapNodeType.Merchant
                        && Array.TrueForAll(graph.nodes[child].outgoingIds, next => graph.nodes[next].type != InfiniteMapNodeType.Merchant),
                        "A merchant was too close on an alternate path");
                }
            var baseline = InfiniteMapGenerator.GenerateTopology(map, seed, ignoreConstraints: true);
            for (int i = 0; i < graph.nodes.Length; i++)
                Check(graph.nodes[i].layer == baseline.nodes[i].layer && graph.nodes[i].position == baseline.nodes[i].position
                    && string.Join(",", graph.nodes[i].outgoingIds) == string.Join(",", baseline.nodes[i].outgoingIds),
                    "Constraints changed route geometry");
            Check(JsonUtility.ToJson(graph) == JsonUtility.ToJson(InfiniteMapGenerator.GenerateTopology(map, seed)),
                "Constrained assignments changed for the same seed");
        }
        var zero = InfiniteSectorGenerationParameters.Resolve(map, null, 1, 2, new[] {
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.NodeWeight, nodeType = InfiniteMapNodeType.Merchant, value = 0 }
        });
        var required = InfiniteMapGenerator.GenerateTopology(map, 23, parameters: zero);
        Check(Array.FindAll(required.nodes, node => node.type == InfiniteMapNodeType.Merchant).Length == 1,
            "A zero weight bypassed the minimum or produced optional merchants");
        merchant.minimum = merchant.maximum = 10;
        merchant.distribution.allowedLayers = new[] { 3 };
        try { InfiniteMapGenerator.GenerateTopology(map, 23); }
        catch (ArgumentException error)
        {
            Check(error.Message.Contains("Merchant") && error.Message.Contains("layer-compatible"), "Conflict did not identify its source");
            return;
        }
        throw new InvalidOperationException("Impossible constraints generated a graph");
    }
    public static void SectorWaveCountProgression()
    {
        var settings = new InfiniteWaveCountSettings();
        foreach (var (sector, start, middle, finish) in new[]
        {
            (1, 4, 6, 7), (3, 5, 7, 8), (5, 6, 8, 9), (7, 7, 9, 10), (13, 10, 10, 10)
        })
            Check(settings.Calculate(sector, 0) == start && settings.Calculate(sector, .5) == middle
                && settings.Calculate(sector, 1) == finish, $"Unexpected wave progression in sector {sector}");
        var battle = new InfiniteMapNode { layer = 2 };
        var graph = new InfiniteMapGraph
        {
            sectorIndex = 3, layerCount = 5,
            nodes = new[] { new InfiniteMapNode { layer = 1, type = InfiniteMapNodeType.Event }, battle }
        };
        Check(settings.Calculate(graph, battle) == 7, "Middle graph layer gave the wrong wave count");
        graph.nodes[0].state = InfiniteMapNodeState.Completed;
        Check(settings.Calculate(graph, battle) == 7, "A visited event changed the wave count");
        Check(settings.Calculate(long.MaxValue, 1) == 10, "Large sector bypassed the wave cap");
        settings.maximumWaveCount = 2;
        Check(settings.Calculate(1, 0) == 2, "Custom wave cap was ignored");
    }

    public static void SectorGenerationModifiers()
    {
        using var scene = new GrazingPreview();
        using var f = new Fixture(scene.Create);
        var map = f.Asset<InfiniteMapConfig>();
        map.routeCount = 1;
        map.combatLayerCount = 2;
        map.nodeTypes = new[]
        {
            new InfiniteMapNodeRule { type = InfiniteMapNodeType.Battle, weight = 20, minimum = 1 },
            new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event, weight = 1 }
        };
        f.config.eventCatalog = EventCatalogFor(f, "abandoned-freighter");
        f.config.sectorConfigurations = new[] { map };
        var mods = new[]
        {
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.NodeWeight, value = 1.5f },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.NodeWeight, value = 2 },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.NodeWeight, nodeType = InfiniteMapNodeType.Event, value = 0 },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.BudgetMultiplier, value = .5f },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.BudgetSpread, value = 3 },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.BudgetSpread, value = -1 }
        };
        string original = JsonUtility.ToJson(map);
        var parameters = InfiniteSectorGenerationParameters.Resolve(map, f.config.eventCatalog, 1.2f, 2, mods);
        Check(parameters.weights[0].effective == 60 && parameters.weights[1].effective == 0
            && parameters.budgetMultiplier == .6f && parameters.budgetSpread == 4, "Incorrect weight or budget accumulation");
        var baseline = InfiniteMapGenerator.GenerateTopology(map, 53, f.config.eventCatalog);
        var neutral = InfiniteMapGenerator.GenerateTopology(map, 53, f.config.eventCatalog,
            InfiniteSectorGenerationParameters.Resolve(map, f.config.eventCatalog, 1, 2, null));
        Check(JsonUtility.ToJson(baseline.nodes[1]) == JsonUtility.ToJson(neutral.nodes[1]), "Empty modifiers altered seeded content");
        var changed = InfiniteMapGenerator.GenerateTopology(map, 53, f.config.eventCatalog, parameters);
        Check(changed.nodes.Length == baseline.nodes.Length && Array.TrueForAll(changed.nodes, n => n.type == InfiniteMapNodeType.Battle),
            "Zero weight or topology invariance failed");
        var reversed = (InfiniteSectorModifier[])mods.Clone();
        Array.Reverse(reversed);
        var repeat = InfiniteMapGenerator.GenerateTopology(map, 53, f.config.eventCatalog,
            InfiniteSectorGenerationParameters.Resolve(map, f.config.eventCatalog, 1.2f, 2, reversed));
        Check(JsonUtility.ToJson(changed.nodes[1]) == JsonUtility.ToJson(repeat.nodes[1]) && JsonUtility.ToJson(map) == original,
            "Modifier order or shared asset was changed");
        var disabled = new[] { new InfiniteSectorModifier { parameter = InfiniteSectorParameter.NodeWeight, value = 0 },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.NodeWeight, nodeType = InfiniteMapNodeType.Event, value = 0 } };
        var fallback = InfiniteSectorGenerationParameters.Resolve(map, f.config.eventCatalog, 1, 2, disabled);
        var fallbackGraph = InfiniteMapGenerator.GenerateTopology(map, 53, f.config.eventCatalog, fallback);
        Check(fallback.diagnostics.Count > 0 && Array.Exists(fallbackGraph.nodes,
            n => n.layer is 1 or 2 && n.type == InfiniteMapNodeType.Battle),
            "Fallback ignored required battles or omitted diagnostics");

        var assets = EventCatalogAsset();
        var firstEvent = assets.events[0];
        var secondEvent = assets.events[1];
        f.config.eventCatalog.events = new[] { firstEvent, secondEvent };
        var pickEvent = typeof(InfiniteEventCatalog).GetMethod("Pick", Fields);
        var anomaly = f.Asset<BattleAnomalyCatalog>();
        var sentinels = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>("Assets/Config/Infinite/Anomalies/Catalog.asset");
        var depletion = Array.Find(sentinels.definitions, item => item.stableId == "energy-depletion");
        var oversaturation = Array.Find(sentinels.definitions, item => item.stableId == "energy-oversaturation");
        Check(depletion != null && oversaturation != null, "Missing existing anomaly definitions");
        anomaly.definitions = new[] { depletion, oversaturation };
        anomaly.generationPresets = new[] { new BattleAnomalyPreset { stableId = "test-preset",
            definitions = new[] { oversaturation }, weight = 100 } };
        map.anomalyCatalog = anomaly;
        var targetWeights = InfiniteSectorGenerationParameters.Resolve(map, f.config.eventCatalog, 1, 2, new[]
        {
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.EventWeight, contentId = firstEvent.id, value = 0 },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.AnomalyWeight, contentId = depletion.stableId, value = 0 },
            new InfiniteSectorModifier { parameter = InfiniteSectorParameter.AnomalyPresetWeight, contentId = "test-preset", value = 0 }
        });
        var pickAnomaly = typeof(BattleAnomalyCatalog).GetMethod("Generate", Fields, null,
            new[] { typeof(int), typeof(int), typeof(InfiniteSectorGenerationParameters) }, null);
        for (int seed = 0; seed < 8; seed++)
        {
            var pickedEvent = (InfiniteMapEventData)pickEvent.Invoke(f.config.eventCatalog, new object[] { seed, 1, targetWeights });
            var pickedAnomaly = (BattleAnomalyPlan)pickAnomaly.Invoke(anomaly, new object[] { seed, 2, targetWeights });
            Check(pickedEvent.eventId == secondEvent.id && pickedAnomaly.entries.Length == 1
                && pickedAnomaly.entries[0].id == oversaturation.stableId && pickedAnomaly.IsValid(),
                "Zero weights or anomaly compatibility were not respected");
        }

        map.combatLayerCount = 0;
        map.nodeTypes = Array.Empty<InfiniteMapNodeRule>();
        f.Start();
        var run = f.run.Current;
        Check(!run.TryQueueSectorModifiers(new[] { new InfiniteSectorModifier { value = float.NaN } }, out _)
            && run.TryQueueSectorModifiers(mods, out _), "Invalid value accepted or batch rejected");
        Check(f.checkpoint.Capture(f.Snapshot()), "Could not save pending modifiers");
        var restored = f.checkpoint.Read().infinite;
        Check(restored.pendingSectorModifiers.Count == mods.Length && restored.sector.generationParameters == null,
            "Pending modifiers were lost or affected the current sector");
        for (int battle = 0; battle < 2; battle++)
        {
            for (int wave = 0; wave < f.run.Current.level.waves.Count; wave++)
                Check(f.run.TryCompleteWave(f.run.Current.currentLevelIndex, wave), "Completion rejected");
            f.run.EnterBetweenLevels();
            Check(f.checkpoint.Capture(f.Snapshot()), "Could not save route boundary");
            if (battle == 0)
                Check(f.run.TrySelectRouteNode(1, out _) && f.checkpoint.Capture(f.Snapshot()), "Terminal battle did not open");
        }
        var stage = typeof(InfiniteRunService).GetMethod("TryStageRouteSector", Fields);
        var commit = typeof(InfiniteRunService).GetMethod("CommitPreparedSector", Fields);
        var args = new object[] { null, null };
        Check((bool)stage.Invoke(f.run, args), (string)args[1]);
        var draft = (InfiniteRunState)args[0];
        Check(run.pendingSectorModifiers.Count == mods.Length && draft.pendingSectorModifiers.Count == 0
            && draft.sector.sectorIndex == 2 && draft.sector.generationParameters.budgetSpread == 4, "Staging consumed the live queue");
        var checkpoint = f.Snapshot();
        checkpoint.infinite = draft;
        Check(f.checkpoint.Capture(checkpoint), "Could not persist staged sector");
        commit.Invoke(f.run, new object[] { draft });
        var saved = f.checkpoint.Read().infinite;
        Check(saved.sector.sectorIndex == 2 && saved.pendingSectorModifiers.Count == 0
            && saved.sector.generationParameters.budgetMultiplier == .5f, "Sector commit did not atomically consume modifiers");
    }

    public static void HardBattleBudgets()
    {
        using var f = new Fixture();
        var map = f.Asset<InfiniteMapConfig>();
        var normalMap = InfiniteMapGenerator.GenerateTopology(map, 41);
        map.hardBattleChance = 1;
        var hardMap = InfiniteMapGenerator.GenerateTopology(map, 41);
        for (int i = 0; i < normalMap.nodes.Length; i++)
            Check(!normalMap.nodes[i].battle.isHard && hardMap.nodes[i].battle.isHard
                && normalMap.nodes[i].battleSeed == hardMap.nodes[i].battleSeed, "Hard assignment changed battle seed or topology");
        var catalog = f.Asset<WaveDifficultyCurveCatalog>();
        var curve = new WaveDifficultyCurveCatalog.Entry();
        Set(curve, "id", "hard-test");
        Set(curve, "curve", AnimationCurve.Linear(0, 0, 1, 1));
        Set(catalog, "entries", new List<WaveDifficultyCurveCatalog.Entry> { curve });
        var before = WaveBudgetGenerator.Generate(catalog, 20, 4, 33, 1, 2);
        var unchanged = WaveBudgetGenerator.GenerateForBattle(catalog, 20, 4, 33, 1, 1, 2);
        var normal = WaveBudgetGenerator.GenerateForBattle(catalog, 20, 4, 33, 1.2f, 1, 2);
        var hard = WaveBudgetGenerator.GenerateForBattle(catalog, 20, 4, 33, 1.2f, 1.4f, 2);
        Check(Math.Abs(normal.BudgetsBeforeSpread[0] - 24d) < .001d
            && Math.Abs(hard.BudgetsBeforeSpread[0] - 33.6d) < .001d, "Wrong normal/hard scaling");
        for (int i = 0; i < 4; i++)
            Check(before.Budgets[i] == unchanged.Budgets[i] && normal.Deviations[i] == hard.Deviations[i]
                && Math.Abs(hard.BudgetsBeforeSpread[i] - normal.BudgetsBeforeSpread[i] * 1.4) < .001,
                "Difficulty changed spread, ordinary budgets or curve scaling");
        Check(WaveBudgetGenerator.GenerateForBattle(catalog, 20000, 4, 33, 1.2f, 1.4f, 2).IsValid,
            "High budget failed within the integer range");
    }

    public static void ProceduralBattleCheckpointAndRollback()
    {
        using var scene = new GrazingPreview();
        using var fixture = new Fixture(scene.Create);
        var config = fixture.config;
        var map = fixture.Asset<InfiniteMapConfig>();
        map.routeCount = 1;
        map.combatLayerCount = 0;
        config.sectorConfigurations = new[] { map };
        config.compositionWavePrefab = fixture.Go("Procedural wave prefab");
        config.compositionWavePrefab.AddComponent<WaveComposition>();
        config.compositionBlueprintCatalog = fixture.Asset<WaveCompositionBlueprintCatalog>();
        config.difficultyCurveCatalog = fixture.Asset<WaveDifficultyCurveCatalog>();
        var curve = new WaveDifficultyCurveCatalog.Entry();
        Set(curve, "id", "test-budget");
        Set(curve, "curve", AnimationCurve.Linear(0, 0, 1, 1));
        Set(config.difficultyCurveCatalog, "entries", new List<WaveDifficultyCurveCatalog.Entry> { curve });
        config.budgetSpread = 0;

        var sources = fixture.Asset<SubwaveCatalog>();
        var definition = SubwaveCatalogDemoAssets.Definition(WaveBlueprintDemoAssets.Source(0), "Procedural test",
            "procedural-test", SubwaveSizeCategory.Small, SubwaveCatalogDemoAssets.Rectangle(0, 0, 4, 4), new Vector2(2, 2));
        fixture.objects.Add(definition);
        sources.Add(definition);
        var blueprint = fixture.Asset<WaveCompositionBlueprint>();
        blueprint.Initialize(fixture.Asset<WaveCompositionField>(), "test-blueprint");
        blueprint.UseCatalog(sources);
        Set(blueprint, "budgetEnabled", true);
        Set(blueprint, "minimumBudgetUtilization", 0f);
        Set(blueprint, "maxBudget", 8);
        var group = blueprint.AddGroup("Original");
        group.settings.minSubwaves = group.settings.maxSubwaves = 1;
        group.settings.spawnTime = new WaveBlueprintSpawnRange(2, 2);
        WaveBlueprintDemoAssets.PaintRect(blueprint, 0, 7, 4, 4, WaveBlueprintCellType.Linked, group.id);
        var copy = blueprint.AddGroup("Mirrored");
        copy.copy = true;
        copy.sourceGroupId = group.id;
        copy.orientation = new WaveBlueprintOrientation { mirrorX = true };
        WaveBlueprintDemoAssets.PaintRect(blueprint, 6, 7, 4, 4, WaveBlueprintCellType.Linked, copy.id);
        Set(config.compositionBlueprintCatalog, "entries", new List<WaveCompositionBlueprint> { blueprint });
        config.useCompositionBlueprints = true;

        var run = fixture.run;
        var entry = new InfiniteEntryService(fixture.saves, fixture.wallet);
        var prepare = typeof(InfiniteRunService).GetMethod("TryPrepareOpeningRoute", Fields);
        var plan = typeof(InfiniteRunService).GetMethod("TryPlanOpeningBattle", Fields);
        var activate = typeof(InfiniteRunService).GetMethod("ActivateOpeningBattle", Fields);
        var args = new object[] { 53, config.difficulty, null, null };
        Check((bool)prepare.Invoke(run, args), (string)args[3]);
        var route = (InfiniteRunState)args[2];
        string initial = JsonUtility.ToJson(route);
        Check(!PlanOpening(out var failed, out string reason) && failed == null
            && reason.Contains("wave 3/4") && reason.Contains("budget 9"), "Partial opening plan was accepted or lacked context: " + reason);
        Check(run.Current == null && !entry.HasPendingEntry && JsonUtility.ToJson(route) == initial,
            "Failed opening plan changed route state or reserved entry");

        Set(blueprint, "maxBudget", 50);
        Check(PlanOpening(out var first, out reason), reason);
        Check(PlanOpening(out var again, out reason)
            && JsonUtility.ToJson(first) == JsonUtility.ToJson(again), "Procedural planning changed with identical inputs");
        Check(first.level.baseBudget == 8 && first.level.difficultyCurveId == "test-budget"
            && first.level.waves.Count == 4 && first.recentBlueprintIds.Count == 3,
            "Opening plan did not include budgets, curve and recent history");
        var planned = first.level.waves[1];
        Check(planned.composition.placements.Count == 2
            && planned.composition.placements.Exists(p => p.orientation.mirrorX && p.startTime == 2),
            "Copied orientation or spawn time was omitted from the plan");

        activate.Invoke(run, new object[] { first });
        Check(run.TryCompleteWave(1, 0) && fixture.checkpoint.Capture(fixture.Snapshot()), "Could not checkpoint after the first wave");
        fixture.saves.Flush();
        // These changes make fresh generation impossible. Saved placements must remain playable.
        config.useCompositionBlueprints = false;
        config.difficultyCurveCatalog = null;
        Set(blueprint, "budgetEnabled", false);
        group.settings.spawnTime = new WaveBlueprintSpawnRange(0, 0);
        var saves = new SaveManager(fixture.root);
        var source = new TemplateInfiniteWaveSource(config);
        var restoredRun = new InfiniteRunService(config, fixture.generator, source);
        using var recovery = fixture.CreateCheckpoint(saves, new PlayerResourceWallet(fixture.resources, saves), restoredRun, new TeamSave());
        Check(recovery.TryPrepareContinue(), "Could not restore the procedural checkpoint");
        Check(restoredRun.Current.currentWaveIndex == 1 && restoredRun.Current.recentBlueprintIds.Count == 3
            && JsonUtility.ToJson(restoredRun.Current.level) == JsonUtility.ToJson(first.level),
            "Checkpoint changed the wave index, history, or procedural plan");
        var instance = fixture.Go("Restored composition");
        var composition = instance.AddComponent<WaveComposition>();
        source.ConfigureInstance(instance, restoredRun.Current.level, 1);
        Check(composition.Seed == planned.seed && composition.Layout.Slots.Count == 2, "Saved schedule or seed was lost");
        for (int i = 0; i < composition.Layout.Slots.Count; i++)
        {
            var slot = composition.Layout.Slots[i];
            var savedSlot = planned.composition.placements[i];
            Check(slot.WorldAnchor == savedSlot.worldAnchor && slot.StartDelay == savedSlot.startTime
                && slot.HasOrientation == !savedSlot.orientation.IsIdentity, "Runtime layout differed from checkpoint");
        }
        config.useCompositionBlueprints = true;
        config.difficultyCurveCatalog = fixture.Asset<WaveDifficultyCurveCatalog>();
        Set(config.difficultyCurveCatalog, "entries", new List<WaveDifficultyCurveCatalog.Entry> { curve });
        Set(blueprint, "budgetEnabled", true);
        FinishBattle(restoredRun);
        string boundary = JsonUtility.ToJson(restoredRun.Current);
        Set(blueprint, "maxBudget", 8);
        Check(!restoredRun.TrySelectRouteNode(1, out reason) && JsonUtility.ToJson(restoredRun.Current) == boundary,
            "Failed subsequent plan advanced the route or changed history");
        Set(blueprint, "maxBudget", 50);
        Check(restoredRun.TrySelectRouteNode(1, out reason), reason);
        Check(restoredRun.Current.level.baseBudget == 9 && restoredRun.Current.level.waves.Count == 7,
            "Second battle did not apply battle growth and its finish-layer position");
        FinishBattle(restoredRun);
        map.hardBattleChance = 1;
        Check(restoredRun.TryPrepareRouteSector(out reason), reason);
        Check(restoredRun.TrySelectRouteNode(0, out reason), reason);
        Check(restoredRun.Current.sector.sectorIndex == 2 && restoredRun.Current.level.baseBudget == 10,
            "Budget growth reset at a sector boundary");
        var hardSave = restoredRun.Current.Copy();
        Check(hardSave.level.isHardBattle && hardSave.level.waves[0].composition.budget == 14
            && restoredRun.TryRestore(hardSave, out reason) && restoredRun.Current.level.isHardBattle,
            "Hard budget or challenge metadata did not survive restoring a generated battle");

        bool PlanOpening(out InfiniteRunState battle, out string error)
        {
            var inputs = new object[] { route, 0, null, null };
            bool success = (bool)plan.Invoke(run, inputs);
            battle = (InfiniteRunState)inputs[2];
            error = (string)inputs[3];
            return success;
        }

        static void FinishBattle(InfiniteRunService session)
        {
            var state = session.Current;
            for (int wave = state.currentWaveIndex; wave < state.level.waves.Count; wave++)
                Check(session.TryCompleteWave(state.currentLevelIndex, wave), "Could not finish a procedural wave");
            session.EnterBetweenLevels();
        }
    }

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

    public static void LayeredMapMixedNodeTypes()
    {
        using var f = new Fixture();
        var config = f.Asset<InfiniteMapConfig>();
        config.firstAnomalyChance = config.lastAnomalyChance = 0f;
        config.runBuffWeight = config.blueprintWeight = 0f;
        var battle = new InfiniteMapNodeRule { type = InfiniteMapNodeType.Battle };
        var events = new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event, weight = 5f,
            minimum = 2, maximum = 4, eventId = "test.signal" };

        foreach (int seed in new[] { -10, 0, 53, 570, int.MaxValue })
        {
            config.nodeTypes = Array.Empty<InfiniteMapNodeRule>();
            var legacy = InfiniteMapGenerator.Generate(config, seed);
            config.nodeTypes = new[] { battle, events };
            var mixed = InfiniteMapGenerator.Generate(config, seed);
            VerifyRouteMap(config, mixed, populated: true);
            Check(JsonUtility.ToJson(mixed) == JsonUtility.ToJson(InfiniteMapGenerator.Generate(config, seed)),
                "Mixed node generation is not deterministic");
            Check(mixed.nodes.Length == legacy.nodes.Length, "Node weights changed the node count");
            int eventCount = 0;
            foreach (var node in mixed.nodes)
            {
                var original = legacy.nodes[node.id];
                Check(original.type == InfiniteMapNodeType.Battle && original.eventData == null,
                    "Legacy configuration generated an Event");
                Check(original.layer == node.layer && original.position == node.position
                    && string.Join(",", original.outgoingIds) == string.Join(",", node.outgoingIds),
                    "Node weights changed the topology");
                if (node.type == InfiniteMapNodeType.Event)
                {
                    eventCount++;
                    Check(node.battle == null && node.eventData.eventId == events.eventId, "Event payload is not independent");
                }
                else
                {
                    Check(node.battleSeed == original.battleSeed, $"Battle seed changed at node {node.id}, seed {seed}");
                    Check(Mathf.Approximately(node.battleBudget, original.battleBudget),
                        $"Budget changed at node {node.id}, seed {seed}: {original.battleBudget:R} / {node.battleBudget:R}");
                    if (original.reward == null)
                        Check(node.reward == null, "An endpoint gained a reward");
                    else
                        Check(node.reward != null && node.reward.rarity == original.reward.rarity
                            && node.reward.resources.metal == original.reward.resources.metal
                            && node.reward.resources.gold == original.reward.resources.gold
                            && node.reward.resources.cores == original.reward.resources.cores,
                            $"Battle rewards changed at node {node.id}, seed {seed}");
                }
            }
            Check(eventCount >= events.minimum && eventCount <= events.maximum, "Event limits were ignored");
        }

        events.weight = 0;
        Check(Array.TrueForAll(InfiniteMapGenerator.Generate(config, 53).nodes, node => node.type == InfiniteMapNodeType.Battle),
            "Disabled Events were generated");
        events.weight = 1;
        battle.weight = 0;
        events.maximum = 2048;
        var eventOnly = InfiniteMapGenerator.Generate(config, 53);
        for (int id = 1; id < eventOnly.nodes.Length - 1; id++)
            Check(eventOnly.nodes[id].type == InfiniteMapNodeType.Event, "Disabled Battle still generated in an interior layer");
    }

    public static void EventOccurrenceLimits()
    {
        using var f = new Fixture();
        var map = f.Asset<InfiniteMapConfig>();
        map.routeCount = 1;
        map.combatLayerCount = 4;
        map.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event, minimum = 4 } };
        var catalog = f.Asset<InfiniteEventCatalog>();
        var unique = f.Asset<InfiniteEventDefinition>();
        unique.id = "unique";
        var twice = f.Asset<InfiniteEventDefinition>();
        twice.id = "twice";
        twice.maxOccurrencesPerRun = 2;
        catalog.events = new[] { unique, twice };

        var graph = InfiniteMapGenerator.GenerateTopology(map, 17, catalog);
        Check(Count(graph, "unique") == 1 && Count(graph, "twice") == 2 && graph.nodes.Length == 6
            && graph.eventDiagnostics.Exists(text => text.Contains("Battle fallback")),
            "The sector did not reserve unique events or diagnose its required fallback");
        Check(JsonUtility.ToJson(graph) == JsonUtility.ToJson(InfiniteMapGenerator.GenerateTopology(map, 17, catalog)),
            "Event reservations were nondeterministic");

        var history = new[] { new InfiniteEventUsage { eventId = "unique", count = 1 } };
        var next = InfiniteMapGenerator.GenerateTopology(map, 17, catalog, eventHistory: history);
        Check(Count(next, "unique") == 0 && Count(next, "twice") == 2,
            "A visited event repeated or an unvisited reservation affected another sector");
        twice.maxOccurrencesPerRun = 0;
        next = InfiniteMapGenerator.GenerateTopology(map, 17, catalog, eventHistory: history);
        Check(Count(next, "twice") == 4, "Unlimited events were exhausted");
        twice.maxOccurrencesPerRun = 2;
        var exhausted = new[] { history[0], new InfiniteEventUsage { eventId = "twice", count = 2 } };
        next = InfiniteMapGenerator.GenerateTopology(map, 17, catalog, eventHistory: exhausted);
        Check(Array.TrueForAll(next.nodes, node => node.type == InfiniteMapNodeType.Battle),
            "Empty event pool generated illegal content");

        static int Count(InfiniteMapGraph graph, string id) => Array.FindAll(graph.nodes, node => node.eventData?.eventId == id).Length;
    }

    public static void SectorRouteCheckpointAndLegacy()
    {
        using var scene = new GrazingPreview();
        using var f = new Fixture(scene.Create);
        f.config.eventCatalog = EventCatalogFor(f, "abandoned-freighter");
        f.Start();
        var legacy = f.Snapshot();
        Check(f.checkpoint.Capture(legacy), "Could not save the old sequential format");
        var events = f.Asset<InfiniteMapConfig>();
        events.routeCount = 1; events.combatLayerCount = 1;
        events.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event, eventId = "test.signal" } };
        var battles = f.Asset<InfiniteMapConfig>();
        battles.routeCount = 1; battles.combatLayerCount = 2;
        f.config.sectorConfigurations = new[] { events, battles };
        Check(f.checkpoint.TryPrepareContinue() && f.run.Current.sector == null, "Old checkpoint gained a route or could not load");

        f.config.goldRewardPerLevel = 5;
        f.Start();
        Check(f.checkpoint.Capture(f.Snapshot()), "Could not save the opening Battle");
        FinishBattle(f.run);
        Check(f.checkpoint.Capture(f.Snapshot()) && f.wallet.Gold == 5, "Victory did not settle before the Event");
        var sector = f.run.Current.sector;
        Check(sector.nodes[0].state == InfiniteMapNodeState.Completed, "Start Battle remained current after victory");
        Check(!f.run.TrySelectRouteNode(2, out _), "An unavailable Battle was selected");
        Check(!f.run.TrySelectRouteNode(1, out _), "Event was treated as a battle");
        Check(CommitFixtureEvent(f.checkpoint, f.run, -1, -1, out var opened), "Event did not open");
        Check(opened.infinite.activeEvent.stageId == "signal" && opened.infinite.sector.nodes[1].state == InfiniteMapNodeState.Current,
            "Opening the event did not preserve its pending visit");
        Check(f.run.TryRestore(opened.infinite, out _), "The initial event checkpoint could not be restored");
        Check(CommitFixtureEvent(f.checkpoint, f.run, 0, 1, out var entered), "Could not enter the hold");
        Check(entered.infinite.activeEvent.stageId == "hold" && entered.infinite.activeEvent.visits[0].choiceIndex == 1,
            "The event did not checkpoint the transition and local visit history");

        var saves = new SaveManager(f.root);
        var wallet = new PlayerResourceWallet(f.resources, saves);
        var run = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
        using var recovery = f.CreateCheckpoint(saves, wallet, run, new TeamSave());
        Check(recovery.TryPrepareContinue(), "The open event could not be loaded from disk");
        run.EnterBetweenLevels();
        Check(run.Current.activeEvent.stageId == "hold" && run.Current.activeEvent.Revision == 1
            && run.Current.sector.nodes[2].state == InfiniteMapNodeState.Unavailable,
            "Resuming the event changed its stage or unlocked the next battle prematurely");
        Check(!CommitFixtureEvent(recovery, run, 0, 0, out _), "A stale choice was accepted");
        Check(CommitFixtureEvent(recovery, run, 1, 1, out var returned)
            && run.TryRestore(returned.infinite, out _) && run.Current.activeEvent.stageId == "signal",
            "Could not return to a visited stage");
        Check(CommitFixtureEvent(recovery, run, 2, 2, out var finished)
            && run.TryRestore(finished.infinite, out _), "Could not finish the event without a reward");
        Check(!CommitFixtureEvent(recovery, run, 2, 2, out _) && wallet.Gold == 5 && wallet.Metal == 0,
            "Event repeated or changed resources despite a reward-free exit");
        var restored = run.Current.sector;
        Check(restored.nodes[1].type == InfiniteMapNodeType.Event && restored.nodes[1].battle == null
            && restored.nodes[1].eventData.eventId == "abandoned-freighter" && run.Current.activeEvent == null
            && restored.nodes[1].state == InfiniteMapNodeState.Completed && restored.nodes[2].state == InfiniteMapNodeState.Available,
            "Completed event did not unlock the connected battle");
        string message;
        int expectedSeed = f.generator.Generate(restored.nodes[2].battleSeed, 2, run.Current.difficulty, f.config.catalog).levelSeed;
        Check(run.TrySelectRouteNode(2, out message) && run.Current.currentLevelIndex == 2
            && run.Current.level.levelSeed == expectedSeed && restored.nodes[2].state == InfiniteMapNodeState.Current,
            "Battle did not enter the existing battle path with its node seed");
        FinishBattle(run);
        Check(run.TryPrepareRouteSector(out message) && run.Current.sector.sectorIndex == 2
            && run.Current.sector.layerCount == 4
            && Array.TrueForAll(run.Current.sector.nodes, node => node.type == InfiniteMapNodeType.Battle),
            "Finishing the sector did not select the next configuration");

        static void FinishBattle(InfiniteRunService run)
        {
            for (int i = 0; i < run.Current.level.waves.Count; i++)
                Check(run.TryCompleteWave(run.Current.currentLevelIndex, i), "Wave could not complete");
            run.EnterBetweenLevels();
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
