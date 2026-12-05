using System;
using System.Collections.Generic;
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
    [SerializeField] private bool previewHasLaser;
    [SerializeField] private List<InfiniteSectorModifier> modifiers = new();
    [SerializeField] private List<InfiniteEventUsage> eventHistory = new();
    private bool showEventHistory;
    private bool ignoreConstraints, showDistribution;
    private bool ignorePortalInfluence;
    private double generationMilliseconds;
    private string constraintCheck;
    private Vector2 eventScroll;
    private bool showModifiers, showModified = true;
    private InfiniteMapGraph baseline, modified;
    private InfiniteSectorGenerationParameters parameters;
    private Vector2 modifierScroll;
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
            baseline = modified = null;
            parameters = null;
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
        previewHasLaser = EditorGUILayout.ToggleLeft("Laser equipped", previewHasLaser);
        previewAdventurer = EditorGUILayout.ToggleLeft("Preview Adventurer bonus", previewAdventurer);
        showEventHistory = EditorGUILayout.Foldout(showEventHistory, "Event History and Exclusions", true);
        if (showEventHistory)
            using (var view = new EditorGUILayout.ScrollViewScope(eventScroll, GUILayout.MaxHeight(145)))
            {
                eventScroll = view.scrollPosition;
                var events = config.infiniteMode?.eventCatalog?.events;
                if (events != null)
                    foreach (var item in events)
                    {
                        if (item == null) continue;
                        var entry = eventHistory.Find(x => x.eventId == item.id);
                        int count = Mathf.Max(0, EditorGUILayout.IntField($"{item.id} previously visited", entry?.count ?? 0));
                        if (entry != null) entry.count = count;
                        else if (count > 0) eventHistory.Add(new InfiniteEventUsage { eventId = item.id, count = count });
                    }
                if (graph?.eventDiagnostics != null)
                    foreach (string diagnostic in graph.eventDiagnostics)
                        EditorGUILayout.HelpBox(diagnostic, MessageType.Info);
            }
        showModifiers = EditorGUILayout.Foldout(showModifiers, "Test Sector Modifiers", true);
        if (showModifiers)
            using (var view = new EditorGUILayout.ScrollViewScope(modifierScroll, GUILayout.MaxHeight(180)))
            {
                modifierScroll = view.scrollPosition;
                InfiniteSectorModifierPreview.DrawInputs(modifiers);
                InfiniteSectorModifierPreview.DrawParameters(parameters);
            }
        ignoreConstraints = EditorGUILayout.ToggleLeft("Ignore node constraints (same seed)", ignoreConstraints);
        ignorePortalInfluence = EditorGUILayout.ToggleLeft("Ignore portal influence (same seed)", ignorePortalInfluence);
        bool valid = config.TryValidate(out string reason, ignoreConstraints);
        if (!valid) EditorGUILayout.HelpBox(reason, MessageType.Error);
        using (new EditorGUI.DisabledScope(!valid))
            if (GUILayout.Button("Generate Graph")) TryGenerate();

        if (!string.IsNullOrEmpty(generationError)) EditorGUILayout.HelpBox(generationError, MessageType.Error);
        if (baseline != null && modified != null)
        {
            bool next = EditorGUILayout.ToggleLeft("Show graph with test modifiers (same seed)", showModified);
            if (next != showModified)
            {
                showModified = next;
                ShowGraph(showModified ? modified : baseline);
            }
        }
        if (graph == null) return;
        EditorGUILayout.LabelField($"Seed {graph.seed}   ·   {graph.layerCount - 2} combat layers   ·   {gridWidth} lanes   ·   {graph.nodes.Length} nodes");
        EditorGUILayout.LabelField("Generation time / placement attempts", $"{generationMilliseconds:0.00} ms / {graph.constraintAttempts}");
        if (GUILayout.Button("Check Node Constraints"))
        {
            InfiniteMapGenerator.VerifyConstraints(graph, config, eventHistory, out constraintCheck);
        }
        if (!string.IsNullOrEmpty(constraintCheck)) EditorGUILayout.HelpBox(constraintCheck, MessageType.Info);
        showDistribution = EditorGUILayout.Foldout(showDistribution, "Node Counts and Constraints", true);
        if (showDistribution)
        {
            var counts = new Dictionary<InfiniteMapNodeType, int>();
            int hardCount = 0;
            foreach (var node in graph.nodes)
            {
                counts.TryGetValue(node.type, out int count);
                counts[node.type] = count + 1;
                if (node.battle?.isHard == true) hardCount++;
            }
            foreach (var rule in config.nodeTypes ?? Array.Empty<InfiniteMapNodeRule>())
            {
                counts.TryGetValue(rule.type, out int count);
                var weight = parameters.weights.Find(w => w.parameter == InfiniteSectorParameter.NodeWeight && w.nodeType == rule.type);
                string maximum = rule.maximum == int.MaxValue ? "—" : rule.maximum.ToString();
                EditorGUILayout.LabelField(rule.type.ToString(), $"{count} · min {rule.minimum}, max {maximum} · weight {rule.weight:G4} → {(showModified && modified != null ? weight.effective : rule.weight):G4}");
            }
            if (config.constraints != null)
                EditorGUILayout.LabelField("Hard Battle", $"{hardCount} · min {config.constraints.hardBattleMinimum}, max {(config.constraints.hardBattleMaximum == 0 ? "—" : config.constraints.hardBattleMaximum.ToString())}");
            if (graph.constraintExclusions != null)
                EditorGUILayout.HelpBox(string.Join("\n", graph.constraintExclusions), MessageType.Info);
        }
        DrawGraph();
        DrawSelectedNode();
    }

    private void TryGenerate()
    {
        generationError = null;
        constraintCheck = null;
        baseline = modified = null;
        parameters = null;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var mode = config.infiniteMode;
            var events = mode?.eventCatalog;
            var first = Ability(firstHull);
            var second = Ability(secondHull);
            baseline = InfiniteMapGenerator.Generate(config, seed, first, second, null, previewHasLaser, events: events, eventHistory: eventHistory,
                ignoreConstraints: ignoreConstraints, ignorePortalInfluence: ignorePortalInfluence);
            parameters = InfiniteSectorGenerationParameters.Resolve(config, events, mode?.budgetMultiplier ?? 1f,
                mode?.budgetSpread ?? 2f, modifiers);
            modified = modifiers.Count == 0 ? null
                : InfiniteMapGenerator.Generate(config, seed, first, second, null, previewHasLaser, parameters, events, eventHistory, ignoreConstraints, ignorePortalInfluence);
            ShowGraph(showModified && modified != null ? modified : baseline);
        }
        catch (ArgumentException error)
        {
            graph = null;
            generationError = error.Message;
            return;
        }
        finally { generationMilliseconds = timer.Elapsed.TotalMilliseconds; }
    }

    private void ShowGraph(InfiniteMapGraph value)
    {
        graph = value;
        constraintCheck = null;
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
            bool isEvent = node.type == InfiniteMapNodeType.Event;
            bool isMerchant = node.type == InfiniteMapNodeType.Merchant;
            bool isPortal = node.type == InfiniteMapNodeType.Portal;
            string label = node.layer == 0 ? "Start" : node.layer == graph.layerCount - 1 ? "Finish"
                : isPortal ? InfinitePreparationPanel.Text("infinite.portal.title")
                : isMerchant ? InfinitePreparationPanel.Text("infinite.merchant.title")
                : isEvent ? $"Event {node.id}" : $"Node {node.id}\nBudget {node.battleBudget:0.#}\n{(node.reward == null ? "" : RewardLabel(node.reward.type))} · Anom. {AnomalyCount(node)}";
            if (node.battle?.isHard == true) label = "Hard · " + label;
            if (node.portalInfluenced) label = "↑ " + label;
            var content = isEvent ? new GUIContent(label, EditorGUIUtility.IconContent("console.infoicon.sml").image) : new GUIContent(label);
            var previous = GUI.backgroundColor;
            if (isPortal) GUI.backgroundColor = node.id == selectedId ? new Color(.78f, .58f, 1f) : new Color(.60f, .40f, .88f);
            else if (node.portalInfluenced) GUI.backgroundColor = new Color(.84f, .72f, 1f);
            else if (isMerchant) GUI.backgroundColor = node.id == selectedId ? new Color(1f, .90f, .45f) : new Color(1f, .77f, .22f);
            else if (isEvent) GUI.backgroundColor = node.id == selectedId ? new Color(1f, .77f, .46f) : new Color(.90f, .65f, .37f);
            else if (node.id == selectedId) GUI.backgroundColor = new Color(.46f, .76f, 1f);
            if (GUI.Button(nodeRects[node.id], content) && selectedId != node.id)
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
        if (node.portalInfluenced) DrawPortalWeights(node);
        if (node.type == InfiniteMapNodeType.Portal)
        {
            EditorGUILayout.LabelField(InfinitePreparationPanel.Text("infinite.portal.title"));
            EditorGUILayout.LabelField("Influence depth", config.portalInfluenceDepth.ToString());
            return;
        }
        if (node.type == InfiniteMapNodeType.Merchant)
        {
            EditorGUILayout.LabelField(InfinitePreparationPanel.Text("infinite.merchant.title"));
            return;
        }
        if (node.type == InfiniteMapNodeType.Event)
        {
            EditorGUILayout.LabelField("Event ID", node.eventData.eventId);
            return;
        }
        EditorGUILayout.LabelField("Battle Difficulty", node.battle?.isHard == true ? "Hard" : "Normal");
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

    private void DrawPortalWeights(InfiniteMapNode node)
    {
        EditorGUILayout.LabelField("Portal weights (before placement filters)", EditorStyles.boldLabel);
        double chance = InfiniteMapGenerator.PortalAnomalyChance(config, graph, node);
        foreach (var rule in config.nodeTypes ?? Array.Empty<InfiniteMapNodeRule>())
        {
            double baseWeight = rule.weight;
            double sectorWeight = baseWeight;
            if (graph.generationParameters != null)
            {
                var weight = graph.generationParameters.weights.Find(row => row.parameter == InfiniteSectorParameter.NodeWeight && row.nodeType == rule.type);
                sectorWeight = weight.effective;
            }
            if (rule.type == InfiniteMapNodeType.Battle)
            {
                Row("Normal Battle", (1d - config.hardBattleChance) * (1d - chance), 1d);
                Row("Hard Battle", config.hardBattleChance * (1d - chance), config.portalHardBattleWeightMultiplier);
                Row("Anomaly Battle", (1d - config.hardBattleChance) * chance, config.portalAnomalyBattleWeightMultiplier);
                Row("Hard + Anomaly", config.hardBattleChance * chance,
                    (double)config.portalHardBattleWeightMultiplier * config.portalAnomalyBattleWeightMultiplier);
            }
            else Row(rule.type.ToString(), 1d, 1d);

            void Row(string label, double proportion, double portalFactor) =>
                EditorGUILayout.LabelField(label, $"{baseWeight * proportion:G4} → {sectorWeight * proportion * portalFactor:G4}");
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
