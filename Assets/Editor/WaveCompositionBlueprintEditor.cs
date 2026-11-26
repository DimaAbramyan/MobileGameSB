using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class WaveCompositionBlueprintEditor : EditorWindow
{
    public enum Brush { Select, Empty, Free, Linked, Subgroup }
    [SerializeField] private WaveCompositionBlueprint blueprint;
    [SerializeField] private WaveCompositionField referenceField;
    [SerializeField] private int seed = 12345;
    [SerializeField] private Brush brush = Brush.Free;
    [SerializeField] private bool rectangle;
    [SerializeField] private float cellSize = 24;
    [SerializeField] private int selectedGroup, selectedSubgroup;
    private bool generatedView;
    private WaveBlueprintPlan plan;
    private Vector2 matrixScroll, propertiesScroll, resultScroll;
    private int selectedCell = -1, dragStart = -1, dragEnd = -1;
    private RectInt selection;
    private string message;
    private bool showFreeSettings;
    private GameObject previewRoot;
    private WavePreviewPlayerWindow previewWindow;
    public WaveCompositionBlueprint Blueprint => blueprint;
    public WaveBlueprintPlan GeneratedPlan => plan;

    [MenuItem("Tools/Waves/Composition Blueprint Editor")]
    public static WaveCompositionBlueprintEditor Open()
    { var window = GetWindow<WaveCompositionBlueprintEditor>("Composition Blueprint"); window.minSize = new Vector2(800, 720); return window; }
    public void SetBlueprint(WaveCompositionBlueprint value, int previewSeed = 12345, bool generate = false)
    { ReleasePreview(); blueprint = value; seed = previewSeed; plan = null; generatedView = false; showFreeSettings = false;
        propertiesScroll = Vector2.zero; selectedCell = -1; selection = default; selectedGroup = selectedSubgroup = 0; if (generate) Generate(); Repaint(); }
    public void Generate() { ReleasePreview(); plan = WaveBlueprintGenerator.Generate(blueprint, seed); generatedView = true; Repaint(); }
    private void OnEnable()
    {
        referenceField = AssetDatabase.LoadAssetAtPath<WaveCompositionField>("Assets/Waves/Compositions/Blueprints/ReferenceField.asset");
        Undo.undoRedoPerformed += Changed;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }
    private void OnDisable()
    { Undo.undoRedoPerformed -= Changed; EditorApplication.playModeStateChanged -= OnPlayModeChanged; ReleasePreview(); }
    private void OnPlayModeChanged(PlayModeStateChange state) { if (state == PlayModeStateChange.ExitingEditMode) ReleasePreview(); }
    private void Changed() { plan = null; ReleasePreview(); blueprint?.Touch(); Repaint(); }
    private void OnGUI()
    {
        DrawToolbar();
        if (blueprint == null) { EditorGUILayout.HelpBox("Create or select a blueprint. New matrices start Empty.", MessageType.Info); return; }
        if (blueprint.Field == null || blueprint.CellCount != blueprint.Field.CellCount)
        {
            referenceField = (WaveCompositionField)EditorGUILayout.ObjectField("Reference Field", referenceField, typeof(WaveCompositionField), false);
            if (blueprint.CellCount == 0 && referenceField != null && GUILayout.Button("Initialize Empty Matrix"))
            { Undo.RecordObject(blueprint, "Initialize matrix"); blueprint.Initialize(referenceField); Dirty(); }
            DrawErrors(blueprint.Validate()); return;
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
            {
                DrawBrushes();
                matrixScroll = EditorGUILayout.BeginScrollView(matrixScroll);
                Rect matrix = GUILayoutUtility.GetRect(blueprint.Field.Columns * cellSize + 1, blueprint.Field.Rows * cellSize + 1, GUILayout.ExpandWidth(false));
                DrawMatrix(matrix); HandleMatrix(matrix);
                GUILayout.Label("Origin: bottom left · X → · Y ↑ · cell " + blueprint.Field.CellSize.ToString("0.000") + " world units");
                EditorGUILayout.EndScrollView();
            }
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(350)))
            {
                propertiesScroll = EditorGUILayout.BeginScrollView(propertiesScroll);
                if (generatedView && plan != null) DrawGenerated(); else DrawProperties();
                DrawErrors(blueprint.Validate());
                if (plan != null) { DrawErrors(plan.errors); foreach (var warning in plan.warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning); DrawErrors(WaveBlueprintBinding.Validate(plan, false)); }
                if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
                EditorGUILayout.EndScrollView();
            }
        }
    }
    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            var selected = (WaveCompositionBlueprint)EditorGUILayout.ObjectField(blueprint, typeof(WaveCompositionBlueprint), false, GUILayout.MinWidth(160));
            if (selected != blueprint) SetBlueprint(selected, seed);
            if (GUILayout.Button("New", EditorStyles.toolbarButton)) NewBlueprint(false);
            using (new EditorGUI.DisabledScope(blueprint == null))
            {
                if (GUILayout.Button("Duplicate", EditorStyles.toolbarButton)) NewBlueprint(true);
                if (GUILayout.Button("Save", EditorStyles.toolbarButton)) AssetDatabase.SaveAssetIfDirty(blueprint);
                if (GUILayout.Button("Validate", EditorStyles.toolbarButton)) message = blueprint.Validate().Count == 0 ? "Blueprint geometry is valid." : "Resolve the errors below.";
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            seed = EditorGUILayout.IntField("Seed", seed, GUILayout.Width(230));
            using (new EditorGUI.DisabledScope(blueprint == null)) if (GUILayout.Button("Generate")) Generate();
            generatedView = GUILayout.Toolbar(generatedView ? 1 : 0, new[] { "Blueprint View", "Generated View" }) == 1;
        }
    }
    private void DrawBrushes()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            brush = (Brush)GUILayout.Toolbar((int)brush, new[] { "Select", "Empty", "Free", "Linked", "Subgroup" });
        }
        using (new EditorGUILayout.HorizontalScope())
        { rectangle = GUILayout.Toggle(rectangle, "Rectangle"); GUILayout.Label("Zoom", GUILayout.Width(38)); cellSize = GUILayout.HorizontalSlider(cellSize, 16, 40); }
    }
    private Color CellColor(int index)
    {
        var cell = blueprint.GetCell(index);
        if (cell.type == WaveBlueprintCellType.Free) return new Color(.18f, .45f, .29f);
        if (cell.type != WaveBlueprintCellType.Linked) return new Color(.11f, .12f, .14f);
        return blueprint.FindGroup(cell.groupId)?.color ?? Color.red;
    }
    private Rect CellRect(Rect matrix, int index)
    { int width = blueprint.Field.Columns; return new Rect(matrix.x + index % width * cellSize, matrix.y + (blueprint.Field.Rows - 1 - index / width) * cellSize, cellSize, cellSize); }
    private void DrawMatrix(Rect matrix)
    {
        for (int i = 0; i < blueprint.CellCount; i++)
        {
            Rect cell = CellRect(matrix, i); EditorGUI.DrawRect(cell, CellColor(i));
            if (generatedView && plan != null)
            {
                for (int slot = 0; slot < plan.placements.Count; slot++)
                    if (Array.IndexOf(plan.placements[slot].cells, i) >= 0)
                    { EditorGUI.DrawRect(new Rect(cell.x + 2, cell.y + 2, cell.width - 4, cell.height - 4), Color.HSVToRGB((slot * .19f) % 1, .45f, .95f)); break; }
            }
            else foreach (var group in blueprint.Groups)
                if (group.mode == WaveBlueprintPartitionMode.ManualPartition)
                    for (int sub = 0; sub < group.subgroups.Count; sub++)
                        if (group.subgroups[sub].cells.Contains(i))
                            EditorGUI.DrawRect(new Rect(cell.x + 3, cell.y + 3, cell.width - 6, cell.height - 6), Color.Lerp(group.color, Color.white, .2f + .2f * (sub % 3)));
            EditorGUI.DrawRect(new Rect(cell.x, cell.y, cell.width, 1), new Color(0, 0, 0, .6f));
            EditorGUI.DrawRect(new Rect(cell.x, cell.y, 1, cell.height), new Color(0, 0, 0, .6f));
            if (i == selectedCell) Outline(cell, Color.white, 2);
            var value = blueprint.GetCell(i);
            if (value.type == WaveBlueprintCellType.Linked)
            {
                int width = blueprint.Field.Columns;
                if (i % width == 0 || blueprint.GetCell(i - 1).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.x, cell.y, 2, cell.height), Color.white);
                if (i % width == width - 1 || blueprint.GetCell(i + 1).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.xMax - 2, cell.y, 2, cell.height), Color.white);
                if (i < width || blueprint.GetCell(i - width).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.x, cell.yMax - 2, cell.width, 2), Color.white);
                if (i >= blueprint.CellCount - width || blueprint.GetCell(i + width).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.x, cell.y, cell.width, 2), Color.white);
            }
        }
        foreach (var group in blueprint.Groups)
        {
            var cells = blueprint.GroupCells(group.id); if (cells.Count == 0) continue;
            var p = WaveBlueprintGeometry.Anchor(cells, blueprint.Field.Columns);
            GUI.Label(new Rect(matrix.x + p.x * cellSize - 35, matrix.yMax - p.y * cellSize - 9, 110, 36), group.displayName + "\n" + Short(group.id), EditorStyles.whiteMiniLabel);
            if (!generatedView) foreach (var sub in group.subgroups)
                if (sub.cells.Count > 0) GUI.Label(new Rect(matrix.x + sub.anchor.x * cellSize - 25, matrix.yMax - sub.anchor.y * cellSize, 80, 18), Short(sub.id), EditorStyles.whiteMiniLabel);
        }
        if (generatedView && plan != null) foreach (var p in plan.placements)
            GUI.Label(new Rect(matrix.x + p.anchor.x * cellSize - 22, matrix.yMax - p.anchor.y * cellSize - 12, 90, 32), "● " + p.startTime.ToString("0.00") + "s\n" + p.sourceDisplayName, EditorStyles.whiteBoldLabel);
        if (rectangle && dragStart >= 0 && dragEnd >= 0)
        { Rect a = CellRect(matrix, dragStart), b = CellRect(matrix, dragEnd); Outline(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax)), Color.yellow, 2); }
        else if (selection.width > 0 && selection.height > 0)
            Outline(new Rect(matrix.x + selection.x * cellSize, matrix.yMax - selection.yMax * cellSize,
                selection.width * cellSize, selection.height * cellSize), Color.cyan, 2);
    }
    static void Outline(Rect rect, Color color, float thickness)
    {
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color); EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color); EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
    }
    private void HandleMatrix(Rect matrix)
    {
        var e = Event.current;
        int index = -1;
        if (matrix.Contains(e.mousePosition))
        { int x = Mathf.FloorToInt((e.mousePosition.x - matrix.x) / cellSize), y = blueprint.Field.Rows - 1 - Mathf.FloorToInt((e.mousePosition.y - matrix.y) / cellSize); index = y * blueprint.Field.Columns + x; }
        if (e.type == EventType.MouseDown && index >= 0 && (e.button == 0 || e.button == 1))
        {
            selectedCell = index; dragStart = dragEnd = index;
            if (brush == Brush.Select && e.button == 0)
            {
                var cell = blueprint.GetCell(index);
                for (int i = 0; i < blueprint.Groups.Count; i++) if (blueprint.Groups[i].id == cell.groupId) selectedGroup = i;
            }
            else { Undo.IncrementCurrentGroup(); Undo.RecordObject(blueprint, "Paint composition matrix"); if (!rectangle) Paint(index, e.button == 1); }
            e.Use(); Repaint();
        }
        if (e.type == EventType.MouseDrag && dragStart >= 0 && index >= 0)
        {
            int previous = dragEnd; dragEnd = index;
            if (!rectangle && brush != Brush.Select)
            {
                int width = blueprint.Field.Columns, dx = index % width - previous % width, dy = index / width - previous / width;
                int steps = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                for (int i = 0; i <= steps; i++)
                { float t = steps == 0 ? 1 : (float)i / steps; Paint(Mathf.RoundToInt(previous / width + dy * t) * width + Mathf.RoundToInt(previous % width + dx * t), e.button == 1); }
            }
            e.Use(); Repaint();
        }
        if (e.type == EventType.MouseUp && dragStart >= 0)
        {
            int columns = blueprint.Field.Columns;
            selection = new RectInt(Mathf.Min(dragStart % columns, dragEnd % columns), Mathf.Min(dragStart / columns, dragEnd / columns),
                Mathf.Abs(dragStart % columns - dragEnd % columns) + 1, Mathf.Abs(dragStart / columns - dragEnd / columns) + 1);
            if (rectangle && brush != Brush.Select)
            {
                int width = blueprint.Field.Columns;
                int x0 = Mathf.Min(dragStart % width, dragEnd % width), x1 = Mathf.Max(dragStart % width, dragEnd % width);
                int y0 = Mathf.Min(dragStart / width, dragEnd / width), y1 = Mathf.Max(dragStart / width, dragEnd / width);
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Paint(y * width + x, e.button == 1);
            }
            dragStart = dragEnd = -1; e.Use(); Repaint();
        }
    }
    private void Paint(int index, bool erase)
    {
        if (generatedView) { message = "Switch to Blueprint View to paint."; return; }
        var group = SelectedGroup;
        if (erase || brush == Brush.Empty) blueprint.SetCell(index, WaveBlueprintCellType.Empty);
        else if (brush == Brush.Free) blueprint.SetCell(index, WaveBlueprintCellType.Free);
        else if (brush == Brush.Linked && group != null) blueprint.SetCell(index, WaveBlueprintCellType.Linked, group.id);
        else if (brush == Brush.Subgroup && group != null && group.mode == WaveBlueprintPartitionMode.ManualPartition && group.subgroups.Count > 0)
        {
            var cell = blueprint.GetCell(index);
            if (cell.groupId != group.id) { message = "Subgroup Brush: paint only inside the selected Linked group."; return; }
            blueprint.SetSubgroupCell(group, group.subgroups[Mathf.Clamp(selectedSubgroup, 0, group.subgroups.Count - 1)], index, true);
        }
        else { message = "Select a group (and a manual subgroup for Subgroup Brush)."; return; }
        Dirty();
    }
    private WaveBlueprintGroup SelectedGroup => blueprint.Groups.Count == 0 ? null : blueprint.Groups[Mathf.Clamp(selectedGroup, 0, blueprint.Groups.Count - 1)];
    private void DrawProperties()
    {
        GUILayout.Label("Blueprint", EditorStyles.boldLabel);
        var so = new SerializedObject(blueprint); so.Update();
        using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(so.FindProperty("blueprintId"));
        EditorGUILayout.PropertyField(so.FindProperty("version"));
        EditorGUILayout.PropertyField(so.FindProperty("sourceMode"), new GUIContent("Content Mode"));
        if (blueprint.SourceMode == WaveBlueprintSourceMode.Catalog)
        {
            EditorGUILayout.PropertyField(so.FindProperty("catalog"));
            if (GUILayout.Button("Open Subwave Catalog")) SubwaveCatalogEditor.Open().SetCatalog(blueprint.Catalog);
        }
        EditorGUILayout.LabelField("Reference Field", blueprint.Field.name + " · " + blueprint.Field.Bounds.size.ToString("F3"));
        if (selection.width > 0) EditorGUILayout.LabelField("Selected Area", selection.width + " × " + selection.height + " cells at " + selection.position);
        if (GUILayout.Button("Add Linked Group")) { Undo.RecordObject(blueprint, "Add group"); blueprint.AddGroup("Group " + (blueprint.Groups.Count + 1)); selectedGroup = blueprint.Groups.Count - 1; Dirty(); GUIUtility.ExitGUI(); }
        if (blueprint.Groups.Count > 0)
        {
            string[] names = new string[blueprint.Groups.Count]; for (int i = 0; i < names.Length; i++) names[i] = blueprint.Groups[i].displayName + " [" + Short(blueprint.Groups[i].id) + "]";
            selectedGroup = EditorGUILayout.Popup("Linked Group", Mathf.Clamp(selectedGroup, 0, names.Length - 1), names);
            var group = SelectedGroup; var property = so.FindProperty("groups").GetArrayElementAtIndex(selectedGroup);
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(property.FindPropertyRelative("id"));
            EditorGUILayout.PropertyField(property.FindPropertyRelative("displayName")); EditorGUILayout.PropertyField(property.FindPropertyRelative("color"));
            EditorGUILayout.PropertyField(property.FindPropertyRelative("mode")); DrawFillSettings(property.FindPropertyRelative("settings"), group.mode == WaveBlueprintPartitionMode.AutoPartition);
            if (group.mode == WaveBlueprintPartitionMode.ManualPartition)
            {
                if (GUILayout.Button("Add Manual Subgroup")) { Undo.RecordObject(blueprint, "Add subgroup"); blueprint.AddSubgroup(group); selectedSubgroup = group.subgroups.Count - 1; Dirty(); GUIUtility.ExitGUI(); }
                if (group.subgroups.Count > 0)
                {
                    var labels = new string[group.subgroups.Count]; for (int i = 0; i < labels.Length; i++) labels[i] = (i + 1) + " · " + Short(group.subgroups[i].id);
                    selectedSubgroup = EditorGUILayout.Popup("Subgroup", Mathf.Clamp(selectedSubgroup, 0, labels.Length - 1), labels);
                    var sub = property.FindPropertyRelative("subgroups").GetArrayElementAtIndex(selectedSubgroup);
                    using (new EditorGUI.DisabledScope(true)) { EditorGUILayout.PropertyField(sub.FindPropertyRelative("id")); EditorGUILayout.PropertyField(sub.FindPropertyRelative("parentGroupId")); }
                    EditorGUILayout.PropertyField(sub.FindPropertyRelative("anchor")); EditorGUILayout.PropertyField(sub.FindPropertyRelative("inheritTime"));
                    using (new EditorGUI.DisabledScope(group.subgroups[selectedSubgroup].inheritTime))
                    {
                        var time = sub.FindPropertyRelative("spawnTime");
                        EditorGUILayout.PropertyField(time.FindPropertyRelative("min"), new GUIContent("Spawn Time Min (s)"));
                        EditorGUILayout.PropertyField(time.FindPropertyRelative("max"), new GUIContent("Spawn Time Max (s)"));
                    }
                    if (group.subgroups[selectedSubgroup].inheritTime) EditorGUILayout.LabelField("Inherited time", group.settings.spawnTime.min + " – " + group.settings.spawnTime.max + " s");
                    if (blueprint.SourceMode == WaveBlueprintSourceMode.Catalog)
                    {
                        EditorGUILayout.PropertyField(sub.FindPropertyRelative("selectionMode"));
                        EditorGUILayout.PropertyField(sub.FindPropertyRelative("allowedSizes"), new GUIContent("Allowed Size Categories"));
                        if (group.subgroups[selectedSubgroup].selectionMode == SubwaveSelectionMode.FixedSource)
                            DrawCatalogSource(sub.FindPropertyRelative("fixedSource"));
                    }
                    else { EditorGUILayout.PropertyField(sub.FindPropertyRelative("source")); EditorGUILayout.PropertyField(sub.FindPropertyRelative("sourceContentId")); EditorGUILayout.PropertyField(sub.FindPropertyRelative("sourceVersion")); }
                    if (GUILayout.Button("Delete Selected Subgroup")) { Undo.RecordObject(blueprint, "Delete subgroup"); group.subgroups.RemoveAt(selectedSubgroup); Dirty(); GUIUtility.ExitGUI(); }
                }
            }
            if (GUILayout.Button("Delete Linked Group and Its Cells")) { Undo.RecordObject(blueprint, "Delete group"); blueprint.RemoveGroup(group.id); Dirty(); GUIUtility.ExitGUI(); }
        }
        GUILayout.Space(8);
        showFreeSettings = EditorGUILayout.Foldout(showFreeSettings || blueprint.Groups.Count == 0
            || selectedCell >= 0 && blueprint.GetCell(selectedCell).type == WaveBlueprintCellType.Free, "Free Defaults (maximum is global)", true);
        if (showFreeSettings) DrawFillSettings(so.FindProperty("freeSettings"));
        if (selectedCell >= 0 && blueprint.GetCell(selectedCell).type == WaveBlueprintCellType.Free)
            foreach (var region in blueprint.FreeRegions()) if (region.Contains(selectedCell))
            {
                string id = WaveBlueprintGeometry.RegionId(region); EditorGUILayout.LabelField("Selected Free Region", id);
                if (GUILayout.Button("Add Override for Exact Region"))
                {
                    bool exists = blueprint.FreeOverrides.Exists(o => o.regionId == id);
                    if (!exists) { Undo.RecordObject(blueprint, "Override free region"); blueprint.FreeOverrides.Add(new WaveBlueprintFreeOverride { regionId = id, exactCells = new List<int>(region), settings = JsonUtility.FromJson<WaveBlueprintFillSettings>(JsonUtility.ToJson(blueprint.FreeSettings)) }); Dirty(); GUIUtility.ExitGUI(); }
                }
            }
        var overrides = so.FindProperty("freeOverrides");
        for (int i = 0; i < overrides.arraySize; i++)
        {
            var item = overrides.GetArrayElementAtIndex(i);
            GUILayout.Label("Free Override " + item.FindPropertyRelative("regionId").stringValue, EditorStyles.boldLabel);
            DrawFillSettings(item.FindPropertyRelative("settings"));
            if (GUILayout.Button("Remove This Free Override")) { overrides.DeleteArrayElementAtIndex(i); break; }
        }
        if (so.ApplyModifiedProperties()) Dirty();
    }
    private void DrawFillSettings(SerializedProperty settings, bool automatic = true)
    {
        var time = settings.FindPropertyRelative("spawnTime");
        EditorGUILayout.PropertyField(time.FindPropertyRelative("min"), new GUIContent("Spawn Time Min (s)"));
        EditorGUILayout.PropertyField(time.FindPropertyRelative("max"), new GUIContent("Spawn Time Max (s)"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("minSubwaves"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("maxSubwaves"));
        if (blueprint.SourceMode == WaveBlueprintSourceMode.Catalog)
        {
            EditorGUILayout.PropertyField(settings.FindPropertyRelative("allowedSizes"), new GUIContent("Allowed Size Categories"));
            EditorGUILayout.PropertyField(settings.FindPropertyRelative("allowedContentIds"), new GUIContent("Allowed Content IDs (empty = all)"), true);
            EditorGUILayout.PropertyField(settings.FindPropertyRelative("leaveUnused"));
            EditorGUILayout.PropertyField(settings.FindPropertyRelative("allowPartial"));
            EditorGUILayout.PropertyField(settings.FindPropertyRelative("maximumAttempts"));
            return;
        }
        if (!automatic) return;
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("leaveUnused"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("allowPartial"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("source"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("sourceContentId"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("sourceVersion"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("maximumAttempts"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("masks"), new GUIContent("Prototype Masks (geometry only)"), true);
    }
    private void DrawCatalogSource(SerializedProperty property)
    {
        if (blueprint.Catalog == null) { EditorGUILayout.PropertyField(property); return; }
        var entries = blueprint.Catalog.Entries; var labels = new string[entries.Count + 1]; labels[0] = "Select Catalog Entry"; int current = 0;
        for (int i = 0; i < entries.Count; i++)
        { labels[i + 1] = entries[i] != null ? entries[i].DisplayName + " [" + Short(entries[i].ContentId) + "]" : "Missing"; if (entries[i] == property.objectReferenceValue) current = i + 1; }
        int next = EditorGUILayout.Popup("Fixed Source", current, labels);
        if (next != current) property.objectReferenceValue = next == 0 ? null : entries[next - 1];
        EditorGUILayout.PropertyField(property, new GUIContent("Entry Asset"));
    }
    private void DrawGenerated()
    {
        GUILayout.Space(10); GUILayout.Label("Generated slots · " + plan.placements.Count, EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Generated Seed", plan.seed.ToString());
        int occupied = 0; foreach (var p in plan.placements) occupied += p.cells.Length;
        EditorGUILayout.LabelField("Occupied / unoccupied", occupied + " / " + (blueprint.CellCount - occupied) + " cells");
        EditorGUILayout.HelpBox("Authored masks reserve cells for the entire composition. Assigned sources are checked against formation and sprite bounds; entry paths and projectiles may leave the mask.", MessageType.Info);
        resultScroll = EditorGUILayout.BeginScrollView(resultScroll, GUILayout.MaxHeight(250));
        foreach (var p in plan.placements)
        {
            EditorGUILayout.LabelField(Short(p.groupId) + "/" + Short(p.subgroupId), p.startTime.ToString("0.00") + " s · " + p.cells.Length + " cells");
            if (plan.sourceMode == WaveBlueprintSourceMode.Catalog)
            {
                EditorGUILayout.LabelField(p.sourceDisplayName + " · v" + p.sourceVersion, p.sourceContentId);
                using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField(p.source, typeof(GameObject), false);
                continue;
            }
            var source = (GameObject)EditorGUILayout.ObjectField(p.source, typeof(GameObject), false);
            if (source != p.source) { ReleasePreview(); p.source = source; p.sourceContentId = null; p.sourceVersion = 1; }
        }
        EditorGUILayout.EndScrollView();
        if (GUILayout.Button("Open Generated Wave in Preview Player"))
        {
            var errors = WaveBlueprintBinding.Validate(plan, true);
            if (errors.Count > 0) { message = string.Join("\n", errors); return; }
            ReleasePreview();
            previewRoot = new GameObject("Generated Blueprint Preview") { hideFlags = HideFlags.HideAndDontSave };
            previewRoot.AddComponent<WaveComposition>().Configure(plan);
            previewWindow = WavePreviewPlayerWindow.Open(previewRoot.GetComponent<Wave>());
        }
        if (GUILayout.Button("Export Generated Layout Asset"))
        {
            var errors = WaveBlueprintBinding.Validate(plan, true);
            if (errors.Count > 0) { message = string.Join("\n", errors); return; }
            string path = EditorUtility.SaveFilePanelInProject("Export generated layout", blueprint.name + "-Seed" + seed, "asset", "Choose a new asset path.");
            if (string.IsNullOrEmpty(path)) return;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) { message = "Choose an unused path; existing assets are not overwritten."; return; }
            var layout = plan.CreateLayout(); layout.hideFlags = HideFlags.None; AssetDatabase.CreateAsset(layout, path); AssetDatabase.SaveAssetIfDirty(layout);
        }
    }
    private void NewBlueprint(bool duplicate)
    {
        if (!duplicate && referenceField == null) { message = "Assign the shared reference field first (select its asset or initialize an existing blueprint)."; return; }
        string path = EditorUtility.SaveFilePanelInProject("Create blueprint", duplicate ? blueprint.name + " Copy" : "WaveBlueprint", "asset", "Choose a new asset path.");
        if (string.IsNullOrEmpty(path)) return;
        if (AssetDatabase.LoadMainAssetAtPath(path) != null) { message = "Choose an unused path."; return; }
        var asset = duplicate ? Instantiate(blueprint) : CreateInstance<WaveCompositionBlueprint>();
        if (duplicate) asset.SetNewIdentity(); else asset.Initialize(referenceField);
        AssetDatabase.CreateAsset(asset, path); AssetDatabase.SaveAssetIfDirty(asset); SetBlueprint(asset, seed);
    }
    private void Dirty() { blueprint.Touch(); EditorUtility.SetDirty(blueprint); plan = null; ReleasePreview(); Repaint(); }
    private void ReleasePreview()
    {
        if (previewRoot == null) return;
        if (previewWindow != null && WavePreviewPlayerWindow.ActivePlayer?.Source == previewRoot.GetComponent<Wave>()) previewWindow.Close();
        DestroyImmediate(previewRoot); previewRoot = null; previewWindow = null;
    }
    static string Short(string id) => string.IsNullOrEmpty(id) ? "?" : id.Length > 9 ? id.Substring(0, 9) : id;
    static void DrawErrors(List<string> errors) { foreach (var error in errors) EditorGUILayout.HelpBox(error, MessageType.Error); }
}

[CustomEditor(typeof(WaveCompositionBlueprint))]
public sealed class WaveCompositionBlueprintInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var blueprint = (WaveCompositionBlueprint)target;
        EditorGUILayout.LabelField("Blueprint", blueprint.Id ?? "Not initialized");
        EditorGUILayout.HelpBox("Edit cells and groups with the visual matrix editor. Generation never overwrites this asset.", MessageType.Info);
        if (GUILayout.Button("Open Composition Blueprint Editor")) WaveCompositionBlueprintEditor.Open().SetBlueprint(blueprint);
        foreach (var error in blueprint.Validate()) EditorGUILayout.HelpBox(error, MessageType.Warning);
    }
}
