using System;
using UnityEditor;
using UnityEngine;

public sealed class InfiniteMapPreviewWindow : EditorWindow
{
    private const string DefaultConfigPath = "Assets/Config/Infinite/InfiniteMap.asset";
    private const float NodeWidth = 134f;
    private const float NodeHeight = 58f;
    private const float LayerSpacing = 190f;
    private const float RowSpacing = 70f;
    private const float Padding = 22f;

    [SerializeField] private InfiniteMapConfig config;
    [SerializeField] private int seed;
    [SerializeField] private HullContentDefinition firstHull;
    [SerializeField] private HullContentDefinition secondHull;
    [SerializeField] private bool previewAdventurer;
    private InfiniteMapGraph graph;
    private Rect[] nodeRects;
    private int gridWidth;
    private Vector2 scroll;
    private Vector2 detailsScroll;
    private string generationError;
    private int selectedId = -1;

    [MenuItem("Tools/Infinite/Map Preview")]
    public static void Open()
    {
        var window = GetWindow<InfiniteMapPreviewWindow>("Infinite Map");
        window.minSize = new Vector2(550f, 550f);
    }

    private void OnEnable()
    {
        if (config != null) return;
        config = AssetDatabase.LoadAssetAtPath<InfiniteMapConfig>(DefaultConfigPath);
        if (config != null) seed = config.previewSeed;
    }

    private void OnGUI()
    {
        var nextConfig = (InfiniteMapConfig)EditorGUILayout.ObjectField("Configuration", config,
            typeof(InfiniteMapConfig), false);
        if (nextConfig != config)
        {
            config = nextConfig;
            if (config != null) seed = config.previewSeed;
            graph = null;
            generationError = null;
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            seed = EditorGUILayout.IntField("Seed", seed);
            if (GUILayout.Button("Next Seed", GUILayout.Width(74f))) seed = unchecked(seed + 1);
            using (new EditorGUI.DisabledScope(config == null))
                if (GUILayout.Button("Use Config Seed", GUILayout.Width(110f))) seed = config.previewSeed;
        }

        if (config == null)
        {
            EditorGUILayout.HelpBox("Choose a Map Generation configuration.", MessageType.Info);
            return;
        }
        firstHull = (HullContentDefinition)EditorGUILayout.ObjectField("First hull", firstHull, typeof(HullContentDefinition), false);
        secondHull = (HullContentDefinition)EditorGUILayout.ObjectField("Second hull", secondHull, typeof(HullContentDefinition), false);
        previewAdventurer = EditorGUILayout.ToggleLeft("Preview Adventurer bonus", previewAdventurer);
        bool valid = config.TryValidate(out string reason);
        if (!valid) EditorGUILayout.HelpBox(reason, MessageType.Error);
        using (new EditorGUI.DisabledScope(!valid))
            if (GUILayout.Button("Generate Graph")) TryGenerate();

        if (!string.IsNullOrEmpty(generationError)) EditorGUILayout.HelpBox(generationError, MessageType.Error);
        if (graph == null) return;
        EditorGUILayout.LabelField($"Seed {graph.seed}   ·   {graph.layerCount - 2} combat layers   ·   {gridWidth} lanes   ·   {graph.nodes.Length} nodes");
        DrawGraph();
        DrawSelectedNode();
    }

    private void TryGenerate()
    {
        generationError = null;
        try { graph = InfiniteMapGenerator.Generate(config, seed, Ability(firstHull), Ability(secondHull)); }
        catch (ArgumentException error)
        {
            graph = null;
            generationError = error.Message;
            return;
        }
        gridWidth = config.gridWidth;
        nodeRects = new Rect[graph.nodes.Length];
        foreach (var node in graph.nodes)
        {
            float x = Padding + node.layer * LayerSpacing;
            float y = Padding + node.position * RowSpacing;
            nodeRects[node.id] = new Rect(x, y, NodeWidth, NodeHeight);
        }
        selectedId = 0;
        scroll = new Vector2(0f, Mathf.Max(0f, nodeRects[0].center.y - position.height * .275f));
        detailsScroll = Vector2.zero;
    }

    private static ActiveAbility Ability(HullContentDefinition hull)
    {
        var prefab = hull != null ? hull.GameplayPrefab : null;
        return prefab != null ? prefab.GetComponent<ParentShip>()?.ActiveAbility : null;
    }

    private void DrawGraph()
    {
        float height = 2f * Padding + NodeHeight + (gridWidth - 1) * RowSpacing;
        float viewportHeight = Mathf.Min(height + 18f, Mathf.Max(230f, position.height * .55f));
        var viewport = GUILayoutUtility.GetRect(0f, viewportHeight, GUILayout.ExpandWidth(true));
        float width = Mathf.Max(viewport.width - 1f, 2f * Padding + NodeWidth + (graph.layerCount - 1) * LayerSpacing);
        scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0f, 0f, width, height));
        EditorGUI.DrawRect(new Rect(0f, 0f, width, height), EditorGUIUtility.isProSkin
            ? new Color(.14f, .16f, .19f) : new Color(.81f, .84f, .88f));

        Handles.BeginGUI();
        foreach (var node in graph.nodes)
        {
            var from = nodeRects[node.id];
            foreach (int targetId in node.outgoingIds)
            {
                var to = nodeRects[targetId];
                bool highlighted = node.id == selectedId || targetId == selectedId;
                using var color = new Handles.DrawingScope(highlighted ? new Color(.32f, .69f, 1f) : new Color(.45f, .53f, .65f));
                Handles.DrawLine(new Vector3(from.xMax, from.center.y), new Vector3(to.xMin, to.center.y),
                    highlighted ? 2.5f : 1.25f);
            }
        }
        Handles.EndGUI();

        foreach (var node in graph.nodes)
        {
            string label = node.layer == 0 ? "Start" : node.layer == graph.layerCount - 1 ? "Finish"
                : $"Node {node.id}\nBudget {node.battleBudget:0.#}\n{RewardLabel(node.reward.type)} · Anom. {AnomalyCount(node)}";
            var previous = GUI.backgroundColor;
            if (node.id == selectedId) GUI.backgroundColor = new Color(.46f, .76f, 1f);
            if (GUI.Button(nodeRects[node.id], label) && selectedId != node.id)
            {
                selectedId = node.id;
                detailsScroll = Vector2.zero;
            }
            GUI.backgroundColor = previous;
        }
        GUI.EndScrollView();
    }

    private void DrawSelectedNode()
    {
        if (selectedId < 0) return;
        var node = graph.nodes[selectedId];
        EditorGUILayout.Space();
        using var details = new EditorGUILayout.ScrollViewScope(detailsScroll, GUILayout.ExpandHeight(true));
        detailsScroll = details.scrollPosition;
        EditorGUILayout.LabelField($"Node {node.id}   ·   Layer {node.layer + 1}   ·   Lane {node.position + 1}", EditorStyles.boldLabel);
        string connections = node.outgoingIds.Length == 0 ? "None" : string.Join(", ", node.outgoingIds);
        EditorGUILayout.LabelField("State / outgoing IDs", $"{node.state} / {connections}");
        if (node.reward == null) return;

        EditorGUILayout.LabelField("Battle budget / seed", $"{node.battleBudget:0.##} / {node.battleSeed}");
        DrawReward(node.reward);
        if (previewAdventurer && config.infiniteMode?.runBuffCatalog?.TryGet(AdventurerRunBuff.Key, out var buff) == true
            && buff is AdventurerRunBuff adventurer)
            EditorGUILayout.LabelField(adventurer.DisplayName, $"+{adventurer.GetBonusFraction(node.anomalyPlan):0.##%}");
        EditorGUILayout.LabelField($"Anomalies ({AnomalyCount(node)})", EditorStyles.boldLabel);
        if (node.anomalyPlan == null) return;
        foreach (var entry in node.anomalyPlan.entries)
        {
            var definitions = config.anomalyCatalog?.definitions;
            var definition = definitions == null ? null : Array.Find(definitions, item => item != null && item.stableId == entry.id);
            EditorGUILayout.LabelField(definition?.GetTitle() ?? entry.id, AnomalyValues(entry.settings));
            string description = definition?.GetDescription();
            if (!string.IsNullOrWhiteSpace(description)) EditorGUILayout.LabelField(description, EditorStyles.wordWrappedLabel);
        }
    }

    private void DrawReward(InfiniteMapReward reward)
    {
        EditorGUILayout.LabelField($"Reward   ·   {RewardLabel(reward.type)}   ·   {reward.rarity}", EditorStyles.boldLabel);
        switch (reward.type)
        {
            case InfiniteMapRewardType.Resources:
                var resources = reward.resources;
                EditorGUILayout.LabelField($"Metal {resources.metal}   ·   Gold {resources.gold}   ·   Chips {resources.cores}");
                break;
            case InfiniteMapRewardType.RunBuff:
                var catalog = config.infiniteMode?.runBuffCatalog;
                if (catalog != null && catalog.TryGet(reward.runBuffId, out var buff))
                {
                    EditorGUILayout.LabelField(buff.DisplayName, buff.Id);
                    EditorGUILayout.LabelField(buff.Description, EditorStyles.wordWrappedLabel);
                }
                else EditorGUILayout.LabelField(reward.runBuffId);
                break;
            case InfiniteMapRewardType.Blueprint:
                EditorGUILayout.LabelField(reward.blueprint.DisplayName, reward.blueprint.Id);
                break;
        }
    }

    private static int AnomalyCount(InfiniteMapNode node) => node.anomalyPlan?.entries.Length ?? 0;

    private static string RewardLabel(InfiniteMapRewardType type) => type == InfiniteMapRewardType.RunBuff
        ? "Run Buff" : type.ToString();

    private static string AnomalyValues(BattleAnomalySettings settings) => settings.kind switch
    {
        BattleAnomalyKind.Ricochet => $"{settings.ricochet.maximumBounces} bounces, {settings.ricochet.probability:P0} chance",
        BattleAnomalyKind.ShieldSuppression => $"Hull ×{settings.hullMultiplier:0.##}",
        BattleAnomalyKind.Nebulae => $"Up to {settings.nebulae.maxActive} clouds",
        BattleAnomalyKind.MeteorShower => $"{settings.meteors.groupSize} meteors every {settings.meteors.interval:0.##} s",
        BattleAnomalyKind.LightAbsorption => $"{settings.lightAbsorption.darkness:P0} darkness · {settings.lightAbsorption.coneRange:0.##} cone range",
        _ => settings.kind.ToString()
    };
}
