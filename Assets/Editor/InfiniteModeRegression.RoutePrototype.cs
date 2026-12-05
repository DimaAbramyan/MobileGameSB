using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public static partial class InfiniteModeRegression
{
    public static void RoutePrototypeVisualsAndPreviewIsolation()
    {
        using var scene = new GrazingPreview();
        using var f = new Fixture(scene.Create);
        f.config.eventCatalog = EventCatalogFor(f, "battery");
        var sector = f.Asset<InfiniteMapConfig>();
        sector.routeCount = 1;
        sector.combatLayerCount = 2;
        sector.firstAnomalyChance = sector.lastAnomalyChance = 1f;
        sector.firstAnomalyCount = sector.lastAnomalyCount = Vector2Int.one;
        sector.anomalyCatalog = f.Asset<BattleAnomalyCatalog>();
        var anomaly = f.Asset<BattleAnomalyDefinition>();
        anomaly.stableId = "map-test";
        sector.anomalyCatalog.definitions = new[] { anomaly };
        sector.nodeTypes = new[] {
            new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event, minimum = 1, maximum = 1 },
            new InfiniteMapNodeRule { type = InfiniteMapNodeType.Battle, minimum = 1, maximum = 1 }
        };
        f.config.sectorConfigurations = new[] { sector };
        f.Start();
        var state = f.run.Current;
        for (int i = 0; i < state.level.waves.Count; i++)
            Check(f.run.TryCompleteWave(1, i), "Initial battle did not finish");
        f.run.EnterBetweenLevels();
        var graph = state.sector;
        var regular = graph.nodes[0];
        var special = Array.Find(graph.nodes, node => node.anomalyPlan?.HasAnomalies == true);
        var mapEvent = Array.Find(graph.nodes, node => node.type == InfiniteMapNodeType.Event);
        Check(special != null && mapEvent != null, "Configured graph did not produce the expected node data");
        string snapshot = JsonUtility.ToJson(state);

        var host = scene.Create("Isolated route view");
        var type = typeof(InfiniteRunState).Assembly.GetType("InfiniteMapRouteView", true);
        var style = new InfiniteMapRouteStyle { nodeSpacing = new(130f, 175f), nodeSize = new(61f, 47f), connectionThickness = 5f };
        var view = Activator.CreateInstance(type, host.transform, graph, style, true);
        var scroll = host.GetComponentInChildren<ScrollRect>(true);
        var buttons = scroll.content.GetComponentsInChildren<Button>(true);
        Check(scroll.vertical && !scroll.horizontal && scroll.inertia && scroll.movementType == ScrollRect.MovementType.Elastic
            && buttons.Length == graph.nodes.Length && buttons.All(button => button.interactable),
            "Prototype did not expose every graph node");
        Check(buttons[regular.id].targetGraphic.color == style.battleColor
            && buttons[special.id].targetGraphic.color == style.anomalyColor
            && buttons[mapEvent.id].targetGraphic.color == style.eventColor, "Wrong battle or event colors");
        int edgeCount = graph.nodes.Sum(node => node.outgoingIds.Length);
        var edges = scroll.content.GetComponentsInChildren<Image>(true).Where(image => image.name == "Route connection").ToArray();
        Check(edges.Length == edgeCount && edges.All(edge => !edge.raycastTarget
            && edge.rectTransform.sizeDelta.y == style.connectionThickness && edge.transform.GetSiblingIndex() < edgeCount),
            "Connections differ from the graph or cover the buttons");
        Check(buttons[regular.id].targetGraphic.rectTransform.sizeDelta == style.nodeSize
            && scroll.content.rect.height >= (graph.layerCount - 1) * style.nodeSpacing.y,
            "Map ignored configured node size or spacing");
        Check(((RectTransform)buttons[^1].transform).anchoredPosition.y > ((RectTransform)buttons[regular.id].transform).anchoredPosition.y,
            "The route does not progress upward");
        buttons[regular.id].onClick.Invoke();
        Check((int)type.GetMethod("TakeSelection").Invoke(view, null) == regular.id, "Completed node click was lost");

        var args = new object[] { regular, null };
        Check((bool)typeof(InfiniteRunService).GetMethod("TryPreviewRouteBattle", Fields).Invoke(f.run, args), (string)args[1]);
        Check(f.run.Current.phase == InfiniteRunPhase.Playing && !ReferenceEquals(state, f.run.Current),
            "Off-route battle did not start on an isolated state");
        typeof(InfiniteRunService).GetMethod("RestoreRouteAfterPreview", Fields).Invoke(f.run, null);
        Check(ReferenceEquals(state, f.run.Current) && JsonUtility.ToJson(state) == snapshot, "Battle preview changed the route");

        var open = new object[] { state, mapEvent.id, f.Snapshot().player, null, null };
        Check((bool)typeof(WaveCheckpointService).GetMethod("TryOpenEventPreview", Fields).Invoke(f.checkpoint, open),
            "Off-route event did not open");
        var choice = new[] { open[3], open[4], 2, null, null };
        Check((bool)typeof(WaveCheckpointService).GetMethod("TryAdvanceEventPreview", Fields).Invoke(f.checkpoint, choice),
            "Event action did not execute");
        Check(((ProgressionSaveData)choice[1]).resources.metal == 1000 && f.wallet.Metal == 0
            && JsonUtility.ToJson(state) == snapshot, "Event preview changed the real wallet or route");
    }
}

