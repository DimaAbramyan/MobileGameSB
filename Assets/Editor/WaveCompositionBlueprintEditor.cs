using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class WaveCompositionBlueprintEditor : EditorWindow
{
    public enum Brush { Select, Empty, Free, Linked, Subgroup, Move }
    [SerializeField] private WaveCompositionBlueprint blueprint;
    [SerializeField] private WaveCompositionField referenceField;
    [SerializeField] private int seed = 12345;
    [SerializeField] private int previewBudget = 10;
    [SerializeField] private bool previewRepetition = true;
    [SerializeField] private int previewWaveCount = 1;
    [SerializeField] private InfiniteModeConfig repetitionConfig;
    private WaveContentRepetition previewUsage;
    [SerializeField] private Brush brush = Brush.Free;
    [SerializeField] private bool rectangle;
    [SerializeField] private float cellSize = 24;
    [SerializeField] private int selectedGroup, selectedSubgroup;
    private bool generatedView;
    private WaveBlueprintPlan plan;
    private Vector2 matrixScroll, propertiesScroll, resultScroll;
    private int selectedCell = -1, dragStart = -1, dragEnd = -1;
    private RectInt selection;
    private WaveBlueprintGridOffset freeBrushOffset, selectionOffset, dragOffset;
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
        propertiesScroll = Vector2.zero; selectedCell = -1; selection = default; selectedGroup = selectedSubgroup = 0;
        freeBrushOffset = selectionOffset = dragOffset = default; dragStart = dragEnd = -1; if (generate) Generate(); Repaint(); }
    public void Generate()
    {
        ReleasePreview();
        plan = GeneratePreview();
        WaveBlueprintBinding.Validate(plan, false, plan.warnings);
        generatedView = true;
        Repaint();
    }

    private WaveBlueprintPlan GeneratePreview()
    {
        float subwave = previewRepetition ? repetitionConfig?.SubwaveRepetitionMultiplier ?? .5f : 1f;
        float mask = previewRepetition ? repetitionConfig?.MaskRepetitionMultiplier ?? .5f : 1f;
        if (!WaveContentRepetition.IsValidMultiplier(subwave) || !WaveContentRepetition.IsValidMultiplier(mask))
        {
            previewUsage = null;
            var failure = new WaveBlueprintPlan();
            failure.errors.Add("Repetition multipliers must be in (0, 1].");
            return failure;
        }
        previewUsage = new WaveContentRepetition(subwave, mask);
        var result = WaveBlueprintGenerator.Generate(blueprint, seed, previewBudget, previewUsage);
        previewUsage.Record(result);
        if (!result.budgetEnabled) return result;
        var random = new InfiniteRandomStream(unchecked((uint)seed) ^ 0x524550454154494FUL);
        for (int wave = 1; wave < previewWaveCount && result.IsValid; wave++)
        {
            result = WaveBlueprintGenerator.Generate(blueprint, unchecked((int)random.Next()), previewBudget, previewUsage);
            previewUsage.Record(result);
            if (!result.IsValid) result.errors.Insert(0, $"Preview wave {wave + 1} could not be generated.");
        }
        return result;
    }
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
                DrawGridOffset();
                matrixScroll = EditorGUILayout.BeginScrollView(matrixScroll);
                Rect matrix = GUILayoutUtility.GetRect(blueprint.Field.Columns * cellSize, blueprint.Field.Rows * CellHeight, GUILayout.ExpandWidth(false));
                DrawMatrix(matrix); HandleMatrix(matrix);
                GUILayout.Label($"Origin: bottom left · X → · Y ↑ · cell {blueprint.Field.CellSize.x:0.##} × {blueprint.Field.CellSize.y:0.##} world units");
                GUILayout.Label("Orange outline: physical battle bounds");
                EditorGUILayout.EndScrollView();
            }
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(350)))
            {
                propertiesScroll = EditorGUILayout.BeginScrollView(propertiesScroll);
                if (generatedView && plan != null) DrawGenerated(); else DrawProperties();
                DrawErrors(blueprint.Validate());
                if (plan != null)
                {
                    if (!generatedView || !plan.budgetEnabled) DrawErrors(plan.errors);
                    foreach (var warning in plan.warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
                    DrawErrors(WaveBlueprintBinding.Validate(plan, false));
                }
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
        if (blueprint != null && blueprint.BudgetEnabled)
        {
            previewBudget = EditorGUILayout.IntField("Preview Budget", previewBudget);
            previewWaveCount = EditorGUILayout.IntSlider("Preview Waves", previewWaveCount, 1, 10);
            previewRepetition = EditorGUILayout.ToggleLeft("Apply Repetition Penalties", previewRepetition);
            repetitionConfig = (InfiniteModeConfig)EditorGUILayout.ObjectField("Repetition Settings", repetitionConfig, typeof(InfiniteModeConfig), false);
        }
    }
    private void DrawBrushes()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            brush = (Brush)GUILayout.Toolbar((int)brush, new[] { "Select", "Empty", "Free", "Linked", "Subgroup", "Move" });
        }
        using (new EditorGUILayout.HorizontalScope())
        { rectangle = GUILayout.Toggle(rectangle, "Rectangle"); GUILayout.Label("Zoom", GUILayout.Width(38)); cellSize = GUILayout.HorizontalSlider(cellSize, 16, 40); }
    }

    private bool EditingFree => brush == Brush.Free || (brush is Brush.Select or Brush.Move) && selectedCell >= 0
        && blueprint.GetCell(selectedCell).type == WaveBlueprintCellType.Free;

    private WaveBlueprintGridOffset ActiveGridOffset => EditingFree ? freeBrushOffset : SelectedGroup?.gridOffset ?? default;

    private void DrawGridOffset()
    {
        bool free = EditingFree;
        var group = free ? null : SelectedGroup;
        var current = ActiveGridOffset;
        bool halfX, halfY;
        using (new EditorGUILayout.HorizontalScope())
        using (new EditorGUI.DisabledScope(!free && group == null))
        {
            GUILayout.Label(free ? "Free" : group?.displayName ?? "Linked Group", GUILayout.MinWidth(70));
            halfX = GUILayout.Toggle((current & WaveBlueprintGridOffset.X) != 0, "Half Cell Offset X");
            halfY = GUILayout.Toggle((current & WaveBlueprintGridOffset.Y) != 0, "Half Cell Offset Y");
        }
        var next = (halfX ? WaveBlueprintGridOffset.X : 0) | (halfY ? WaveBlueprintGridOffset.Y : 0);
        if (next == current) return;

        Undo.RecordObject(blueprint, "Change half-cell offset");
        if (free)
        {
            var area = SelectedFreeArea();
            if (area != null && !blueprint.TrySetFreeOffset(area, next))
            { message = "The shifted Free area would overlap occupied cells or leave the matrix."; return; }
            freeBrushOffset = next;
            if (area == null) { Repaint(); return; }
        }
        else if (!blueprint.TrySetGroupOffset(group, next))
        { message = "The shifted group would overlap occupied cells or leave the matrix."; return; }
        selectionOffset = next;
        RefreshGeometryPreview();
    }

    private List<int> SelectedFreeArea()
    {
        if (selectedCell < 0 || blueprint.GetCell(selectedCell).type != WaveBlueprintCellType.Free) return null;
        var selected = blueprint.GetCell(selectedCell);
        if (!selected.copy) return blueprint.FreeRegions().Find(area => area.Contains(selectedCell));
        var cells = new List<int>();
        for (int i = 0; i < blueprint.CellCount; i++)
        {
            var cell = blueprint.GetCell(i);
            if (cell.type == WaveBlueprintCellType.Free && cell.copy && cell.gridOffset == selected.gridOffset) cells.Add(i);
        }
        return WaveBlueprintGeometry.Components(cells, blueprint.Field.Columns, blueprint.Field.Rows).Find(area => area.Contains(selectedCell));
    }
    private Color CellColor(int index)
    {
        var cell = blueprint.GetCell(index);
        if (cell.type == WaveBlueprintCellType.Free) return new Color(.18f, .45f, .29f);
        if (cell.type != WaveBlueprintCellType.Linked) return new Color(.11f, .12f, .14f);
        return blueprint.FindGroup(cell.groupId)?.color ?? Color.red;
    }
    private float CellHeight => cellSize * blueprint.Field.CellSize.y / blueprint.Field.CellSize.x;

    private Rect CellRect(Rect matrix, int index, WaveBlueprintGridOffset gridOffset)
    {
        int width = blueprint.Field.Columns;
        Vector2 offset = WaveBlueprintGeometry.Offset(gridOffset);
        return new Rect(matrix.x + (index % width + offset.x) * cellSize,
            matrix.y + (blueprint.Field.Rows - 1 - index / width - offset.y) * CellHeight, cellSize, CellHeight);
    }
    private void DrawMatrix(Rect matrix)
    {
        EditorGUI.DrawRect(matrix, new Color(.11f, .12f, .14f));
        for (int i = 0; i < blueprint.CellCount; i++)
        {
            var value = blueprint.GetCell(i);
            if (value.type == WaveBlueprintCellType.Empty) continue;
            Rect cell = CellRect(matrix, i, blueprint.GetGridOffset(i));
            EditorGUI.DrawRect(cell, CellColor(i));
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
            if (value.copy || value.type == WaveBlueprintCellType.Linked && blueprint.FindGroup(value.groupId)?.copy == true)
                EditorGUI.DrawRect(new Rect(cell.x + 3, cell.y + 3, 4, 4), Color.cyan);
            if (value.type == WaveBlueprintCellType.Linked)
            {
                int width = blueprint.Field.Columns;
                if (i % width == 0 || blueprint.GetCell(i - 1).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.x, cell.y, 2, cell.height), Color.white);
                if (i % width == width - 1 || blueprint.GetCell(i + 1).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.xMax - 2, cell.y, 2, cell.height), Color.white);
                if (i < width || blueprint.GetCell(i - width).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.x, cell.yMax - 2, cell.width, 2), Color.white);
                if (i >= blueprint.CellCount - width || blueprint.GetCell(i + width).groupId != value.groupId) EditorGUI.DrawRect(new Rect(cell.x, cell.y, cell.width, 2), Color.white);
            }
        }
        DrawActiveGrid(matrix);
        if (selectedCell >= 0 && blueprint.GetCell(selectedCell).type == WaveBlueprintCellType.Empty)
            Outline(CellRect(matrix, selectedCell, selectionOffset), Color.white, 2);
        foreach (var group in blueprint.Groups)
        {
            var cells = blueprint.GroupCells(group.id); if (cells.Count == 0) continue;
            var offset = WaveBlueprintGeometry.Offset(group.gridOffset);
            var p = WaveBlueprintGeometry.Anchor(cells, blueprint.Field.Columns) + offset;
            GUI.Label(new Rect(matrix.x + p.x * cellSize - 35, matrix.yMax - p.y * CellHeight - 9, 110, 36),
                group.displayName + (group.copy ? " (Copy)" : "") + "\n" + Short(group.id), EditorStyles.whiteMiniLabel);
            if (!generatedView && !group.copy) foreach (var sub in group.subgroups)
                if (sub.cells.Count > 0) GUI.Label(new Rect(matrix.x + (sub.anchor.x + offset.x) * cellSize - 25, matrix.yMax - (sub.anchor.y + offset.y) * CellHeight, 80, 18), Short(sub.id), EditorStyles.whiteMiniLabel);
        }
        if (generatedView && plan != null) foreach (var p in plan.placements)
            GUI.Label(new Rect(matrix.x + p.anchor.x * cellSize - 22, matrix.yMax - p.anchor.y * CellHeight - 12, 90, 32), "● " + p.startTime.ToString("0.00") + "s\n" + p.sourceDisplayName, EditorStyles.whiteBoldLabel);
        Rect gridBounds = blueprint.Field.Bounds;
        Rect battleBounds = WaveCompositionField.BattleBounds;
        float left = (battleBounds.xMin - gridBounds.xMin) / gridBounds.width;
        float right = (battleBounds.xMax - gridBounds.xMin) / gridBounds.width;
        float bottom = (gridBounds.yMax - battleBounds.yMin) / gridBounds.height;
        float top = (gridBounds.yMax - battleBounds.yMax) / gridBounds.height;
        Outline(Rect.MinMaxRect(matrix.x + left * matrix.width, matrix.y + top * matrix.height,
            matrix.x + right * matrix.width, matrix.y + bottom * matrix.height), new Color(1f, .55f, .15f), 1f);
        if (rectangle && dragStart >= 0 && dragEnd >= 0)
        { Rect a = CellRect(matrix, dragStart, dragOffset), b = CellRect(matrix, dragEnd, dragOffset); Outline(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax)), Color.yellow, 2); }
        else if (selection.width > 0 && selection.height > 0)
        {
            var offset = WaveBlueprintGeometry.Offset(selectionOffset);
            Outline(new Rect(matrix.x + (selection.x + offset.x) * cellSize, matrix.yMax - (selection.yMax + offset.y) * CellHeight,
                selection.width * cellSize, selection.height * CellHeight), Color.cyan, 2);
        }
    }

    private void DrawActiveGrid(Rect matrix)
    {
        Vector2 offset = WaveBlueprintGeometry.Offset(ActiveGridOffset);
        Color color = new(.65f, .8f, 1f, .24f);
        for (float x = offset.x; x <= blueprint.Field.Columns; x++)
            EditorGUI.DrawRect(new Rect(matrix.x + x * cellSize, matrix.y, 1f, matrix.height), color);
        for (float y = offset.y; y <= blueprint.Field.Rows; y++)
            EditorGUI.DrawRect(new Rect(matrix.x, matrix.yMax - y * CellHeight, matrix.width, 1f), color);
    }
    static void Outline(Rect rect, Color color, float thickness)
    {
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color); EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color); EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
    }
    private void HandleMatrix(Rect matrix)
    {
        var e = Event.current;
        if (generatedView) return;
        int index = HitCell(matrix, e.mousePosition, dragStart >= 0 ? dragOffset : ActiveGridOffset);
        if (e.type == EventType.MouseDown && (brush is Brush.Select or Brush.Empty or Brush.Move || e.button == 1))
            index = HitPaintedCell(matrix, e.mousePosition, index);
        if (e.type == EventType.MouseDown && index >= 0 && (e.button == 0 || e.button == 1))
        {
            selectedCell = index; dragStart = dragEnd = index;
            var cell = blueprint.GetCell(index);
            dragOffset = brush is Brush.Select or Brush.Empty or Brush.Move || e.button == 1
                ? cell.type == WaveBlueprintCellType.Empty ? ActiveGridOffset : blueprint.GetGridOffset(index)
                : ActiveGridOffset;
            if (brush is Brush.Select or Brush.Move && e.button == 0)
            {
                for (int i = 0; i < blueprint.Groups.Count; i++) if (blueprint.Groups[i].id == cell.groupId) selectedGroup = i;
                if (cell.type == WaveBlueprintCellType.Free) freeBrushOffset = cell.gridOffset;
                if (brush == Brush.Move && cell.type == WaveBlueprintCellType.Empty) dragStart = dragEnd = -1;
            }
            else if (brush != Brush.Move)
            {
                Undo.IncrementCurrentGroup();
                Undo.RecordObject(blueprint, "Paint composition matrix");
                if (!rectangle) Paint(index, e.button == 1);
            }
            e.Use(); Repaint();
        }
        if (e.type == EventType.MouseDrag && dragStart >= 0 && index >= 0)
        {
            int previous = dragEnd; dragEnd = index;
            if (!rectangle && brush is not (Brush.Select or Brush.Move))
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
            if (brush == Brush.Move)
            {
                var delta = new Vector2Int(dragEnd % columns - dragStart % columns, dragEnd / columns - dragStart / columns);
                if (e.button == 0 && index >= 0 && delta != Vector2Int.zero)
                {
                    Undo.RecordObject(blueprint, "Move matrix group");
                    var freeArea = SelectedFreeArea();
                    bool moved = freeArea != null ? blueprint.TryMoveFreeArea(freeArea, delta)
                        : blueprint.TryMoveGroup(SelectedGroup, delta);
                    if (moved)
                    { selectedCell = dragEnd; selection = default; RefreshGeometryPreview(); }
                    else message = "The moved group would overlap occupied cells or leave the matrix.";
                }
                dragStart = dragEnd = -1; e.Use(); Repaint(); return;
            }
            selection = new RectInt(Mathf.Min(dragStart % columns, dragEnd % columns), Mathf.Min(dragStart / columns, dragEnd / columns),
                Mathf.Abs(dragStart % columns - dragEnd % columns) + 1, Mathf.Abs(dragStart / columns - dragEnd / columns) + 1);
            selectionOffset = dragOffset;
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

    private int HitCell(Rect matrix, Vector2 mouse, WaveBlueprintGridOffset gridOffset)
    {
        if (!matrix.Contains(mouse)) return -1;
        var offset = WaveBlueprintGeometry.Offset(gridOffset);
        int x = Mathf.FloorToInt((mouse.x - matrix.x) / cellSize - offset.x);
        int y = Mathf.CeilToInt((matrix.yMax - mouse.y) / CellHeight - offset.y) - 1;
        int width = blueprint.Field.Columns, height = blueprint.Field.Rows;
        return x >= 0 && y >= 0 && x + 1 + offset.x <= width && y + 1 + offset.y <= height ? y * width + x : -1;
    }

    private int HitPaintedCell(Rect matrix, Vector2 mouse, int fallback)
    {
        for (int offset = 0; offset < 4; offset++)
        {
            var gridOffset = (WaveBlueprintGridOffset)offset;
            int cell = HitCell(matrix, mouse, gridOffset);
            if (cell >= 0 && blueprint.GetCell(cell).type != WaveBlueprintCellType.Empty
                && blueprint.GetGridOffset(cell) == gridOffset) return cell;
        }
        return fallback;
    }

    private void Paint(int index, bool erase)
    {
        var group = SelectedGroup;
        if (blueprint.GetCell(index).type != WaveBlueprintCellType.Empty && blueprint.GetGridOffset(index) != dragOffset)
        { message = "That cell belongs to another grid offset."; return; }
        if (!erase && (brush is Brush.Free or Brush.Linked) && !blueprint.CanPlaceCell(index, dragOffset))
        { message = "The shifted cell would overlap an occupied cell or leave the matrix."; return; }
        if (erase || brush == Brush.Empty) blueprint.SetCell(index, WaveBlueprintCellType.Empty);
        else if (brush == Brush.Free) blueprint.SetCell(index, WaveBlueprintCellType.Free, gridOffset: dragOffset);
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
        DrawBudgetSettings(so);
        EditorGUILayout.PropertyField(so.FindProperty("sourceMode"), new GUIContent("Content Mode"));
        if (blueprint.SourceMode == WaveBlueprintSourceMode.Catalog)
        {
            EditorGUILayout.PropertyField(so.FindProperty("catalog"));
            if (GUILayout.Button("Open Subwave Catalog")) SubwaveCatalogEditor.Open().SetCatalog(blueprint.Catalog);
        }
        EditorGUILayout.LabelField("Reference Field", blueprint.Field.name + " · " + blueprint.Field.Bounds.size.ToString("F3"));
        if (selection.width > 0) EditorGUILayout.LabelField("Selected Area", selection.width + " × " + selection.height + " cells at " + selection.position);
        if (selectedCell >= 0 && blueprint.GetCell(selectedCell).type == WaveBlueprintCellType.Free) DrawFreeCopy();
        if (GUILayout.Button("Add Linked Group")) { Undo.RecordObject(blueprint, "Add group"); blueprint.AddGroup("Group " + (blueprint.Groups.Count + 1)); selectedGroup = blueprint.Groups.Count - 1; Dirty(); GUIUtility.ExitGUI(); }
        if (blueprint.Groups.Count > 0)
        {
            string[] names = new string[blueprint.Groups.Count]; for (int i = 0; i < names.Length; i++) names[i] = blueprint.Groups[i].displayName + " [" + Short(blueprint.Groups[i].id) + "]";
            int pickedGroup = EditorGUILayout.Popup("Linked Group", Mathf.Clamp(selectedGroup, 0, names.Length - 1), names);
            if (pickedGroup != selectedGroup) { selectedGroup = pickedGroup; selectedCell = -1; selection = default; }
            var group = SelectedGroup; var property = so.FindProperty("groups").GetArrayElementAtIndex(selectedGroup);
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(property.FindPropertyRelative("id"));
            EditorGUILayout.PropertyField(property.FindPropertyRelative("displayName")); EditorGUILayout.PropertyField(property.FindPropertyRelative("color"));
            var copy = property.FindPropertyRelative("copy");
            EditorGUILayout.PropertyField(copy, new GUIContent("Copy"));
            if (copy.boolValue) DrawGroupCopy(group, property);
            else
            {
                EditorGUILayout.PropertyField(property.FindPropertyRelative("mode"));
                DrawFillSettings(property.FindPropertyRelative("settings"), group.mode == WaveBlueprintPartitionMode.AutoPartition);
            }
            if (!copy.boolValue && group.mode == WaveBlueprintPartitionMode.ManualPartition)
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
                        EditorGUILayout.PropertyField(sub.FindPropertyRelative("allowedRoles"));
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
        if (selectedCell >= 0 && blueprint.GetCell(selectedCell).type == WaveBlueprintCellType.Free && !blueprint.GetCell(selectedCell).copy)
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

    private static WaveBlueprintOrientation DrawOrientation(WaveBlueprintOrientation orientation)
    {
        orientation.mirrorX = EditorGUILayout.Toggle("Mirror X", orientation.mirrorX);
        orientation.mirrorY = EditorGUILayout.Toggle("Mirror Y", orientation.mirrorY);
        orientation.rotation = (WaveBlueprintRotation)EditorGUILayout.Popup("Rotation", (int)orientation.rotation,
            new[] { "0°", "90°", "180°", "270°" });
        return orientation;
    }

    private void DrawGroupCopy(WaveBlueprintGroup group, SerializedProperty property)
    {
        var transform = property.FindPropertyRelative("orientation");
        var previous = new WaveBlueprintOrientation
        {
            mirrorX = transform.FindPropertyRelative("mirrorX").boolValue,
            mirrorY = transform.FindPropertyRelative("mirrorY").boolValue,
            rotation = (WaveBlueprintRotation)transform.FindPropertyRelative("rotation").intValue
        };
        var orientation = DrawOrientation(previous);
        var source = property.FindPropertyRelative("sourceGroupId");
        var choices = new List<string> { string.IsNullOrEmpty(source.stringValue) ? "Select Linked Group" : "Invalid or unavailable source" };
        var sources = new List<WaveBlueprintGroup> { null };
        var orientations = new List<WaveBlueprintOrientation> { default };
        int current = 0;
        foreach (var candidate in blueprint.Groups)
        {
            if (!blueprint.TryFindGroupCopyOrientation(group, candidate, orientation, out var compatible)) continue;
            sources.Add(candidate);
            orientations.Add(compatible);
            choices.Add(candidate.displayName + " [" + Short(candidate.id) + "]");
            if (candidate.id == source.stringValue) current = sources.Count - 1;
        }
        int next = EditorGUILayout.Popup("Source", current, choices.ToArray());
        bool sourceChanged = next != current;
        var sourceGroup = sourceChanged ? sources[next] : blueprint.FindGroup(source.stringValue);
        if (sourceChanged && sourceGroup != null) orientation = orientations[next];
        bool compatibleTransform = blueprint.CanCopyGroup(group, sourceGroup, orientation);
        if (compatibleTransform && (sourceChanged || orientation.rotation != previous.rotation
            || !blueprint.CanCopyGroup(group, sourceGroup, previous)))
        {
            var offset = WaveBlueprintGeometry.TransformOffset(sourceGroup.gridOffset, orientation);
            if (blueprint.CanSetGroupOffset(group, offset))
                property.FindPropertyRelative("gridOffset").intValue = (int)offset;
            else
                message = "The transformed offset would overlap occupied cells or leave the matrix. The target offset was kept.";
        }
        if (!compatibleTransform && !string.IsNullOrEmpty(sourceChanged ? sourceGroup?.id : source.stringValue))
            EditorGUILayout.HelpBox(current != 0
                ? "The selected transformation does not match the target cells. Adjust Mirror X, Mirror Y or Rotation."
                : "The saved source has no matching transformation or would create a circular reference.",
                MessageType.Warning);
        transform.FindPropertyRelative("mirrorX").boolValue = orientation.mirrorX;
        transform.FindPropertyRelative("mirrorY").boolValue = orientation.mirrorY;
        transform.FindPropertyRelative("rotation").intValue = (int)orientation.rotation;
        if (sourceChanged) source.stringValue = sourceGroup?.id ?? "";
    }

    private void DrawFreeCopy()
    {
        var cell = blueprint.GetCell(selectedCell);
        int width = blueprint.Field.Columns;
        GUILayout.Label($"Free Cell ({selectedCell % width}, {selectedCell / width})", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        bool copy = EditorGUILayout.Toggle("Copy", cell.copy);
        var orientation = cell.orientation;
        int source = cell.copy ? cell.sourceCell : -1;
        if (copy)
        {
            var ids = new List<int> { -1 };
            var choices = new List<string> { "Select Free Cell" };
            int current = 0;
            for (int i = 0; i < blueprint.CellCount; i++)
            {
                if (!blueprint.CanCopyFree(selectedCell, i)) continue;
                ids.Add(i);
                choices.Add($"({i % width}, {i / width})");
                if (i == source) current = ids.Count - 1;
            }
            int next = EditorGUILayout.Popup("Source", current, choices.ToArray());
            if (next != current) source = ids[next];
            orientation = DrawOrientation(orientation);
            EditorGUILayout.HelpBox("For a multi-cell subwave, map its entire footprint with the same transformation. Empty source cells stay empty.", MessageType.Info);
        }
        if (!EditorGUI.EndChangeCheck()) return;
        Undo.RecordObject(blueprint, "Edit Free cell copy");
        if (copy && source >= 0 && (!cell.copy || source != cell.sourceCell || orientation.rotation != cell.orientation.rotation))
        {
            var offset = WaveBlueprintGeometry.TransformOffset(blueprint.GetGridOffset(source), orientation);
            if (!blueprint.TrySetFreeOffset(new[] { selectedCell }, offset))
            { message = "The transformed offset would overlap occupied cells or leave the matrix."; return; }
            freeBrushOffset = offset;
        }
        blueprint.SetFreeCopy(selectedCell, copy, source, orientation);
        RefreshGeometryPreview();
        GUIUtility.ExitGUI();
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
            EditorGUILayout.PropertyField(settings.FindPropertyRelative("allowedRoles"));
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
        if (plan.budgetEnabled && plan.IsValid && previewUsage != null && blueprint.Catalog != null)
            DrawRepetitionWeights();
        EditorGUILayout.LabelField("Generated Seed", plan.seed.ToString());
        if (plan.budgetEnabled)
        {
            EditorGUILayout.LabelField("Allocated Budget", plan.allocatedBudget.ToString());
            EditorGUILayout.LabelField("Spent Budget", plan.spentBudget.ToString());
            EditorGUILayout.LabelField("Remaining Budget", plan.RemainingBudget.ToString());
            EditorGUILayout.LabelField("Minimum Spent", plan.minimumSpent.ToString());
            EditorGUILayout.LabelField("Budget Utilization", plan.BudgetUtilization.ToString("P1"));
            EditorGUILayout.LabelField("Generation Attempts", plan.generationAttempts.ToString());
            EditorGUILayout.LabelField("Generation Result", plan.IsValid ? "Success" : "Failed");
            DrawErrors(plan.errors);
        }
        int occupied = 0; foreach (var p in plan.placements) occupied += p.cells.Length;
        EditorGUILayout.LabelField("Occupied / unoccupied", occupied + " / " + (blueprint.CellCount - occupied) + " cells");
        EditorGUILayout.HelpBox("Painted cells determine placement. Formation and sprite overflow is advisory. Entry paths and projectiles may leave the mask.", MessageType.Info);
        resultScroll = EditorGUILayout.BeginScrollView(resultScroll, GUILayout.MaxHeight(250));
        foreach (var p in plan.placements)
        {
            EditorGUILayout.LabelField(Short(p.groupId) + "/" + Short(p.subgroupId), p.startTime.ToString("0.00") + " s · " + p.cells.Length + " cells");
            if (plan.sourceMode == WaveBlueprintSourceMode.Catalog || !string.IsNullOrEmpty(p.copiedSeedKey))
            {
                EditorGUILayout.LabelField(p.sourceDisplayName + " · v" + p.sourceVersion, p.sourceContentId);
                using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField(p.source, typeof(GameObject), false);
                continue;
            }
            var source = (GameObject)EditorGUILayout.ObjectField(p.source, typeof(GameObject), false);
            if (source != p.source)
            {
                ReleasePreview(); p.source = source; p.sourceContentId = null; p.sourceVersion = 1;
                foreach (var copy in plan.placements)
                {
                    if (copy.copiedSeedKey != p.groupId + "/" + p.subgroupId) continue;
                    copy.source = source; copy.sourceContentId = null; copy.sourceVersion = 1;
                }
            }
        }
        EditorGUILayout.EndScrollView();
        if (GUILayout.Button("Open Generated Wave in Preview Player"))
        {
            var errors = WaveBlueprintBinding.Validate(plan, true, allowBudgetPreviewFallback: true);
            if (errors.Count > 0) { message = string.Join("\n", errors); return; }
            ReleasePreview();
            previewRoot = new GameObject("Generated Blueprint Preview") { hideFlags = HideFlags.HideAndDontSave };
            previewRoot.AddComponent<WaveComposition>().ConfigurePreview(plan);
            previewWindow = WavePreviewPlayerWindow.Open(previewRoot.GetComponent<Wave>());
        }
        using (new EditorGUI.DisabledScope(plan.isBudgetPreviewFallback))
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
    private bool showRepetitionWeights;
    private void DrawRepetitionWeights()
    {
        showRepetitionWeights = EditorGUILayout.Foldout(showRepetitionWeights, "Repetition Weights After Preview", true);
        if (!showRepetitionWeights) return;
        var shownMasks = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in blueprint.Catalog.Entries)
        {
            if (item == null || !item.Enabled || item.FootprintMask == null || item.FootprintMask.Count == 0) continue;
            int count = previewUsage.SubwaveUses(item.ContentId);
            double effective = WaveContentRepetition.EffectiveWeight(item.SelectionWeight, previewUsage.SubwaveMultiplier, count);
            EditorGUILayout.LabelField(item.DisplayName, $"{count} uses · {item.SelectionWeight:G4} → {effective:G4}");
            string mask = previewUsage.MaskId(item);
            if (!shownMasks.Add(mask)) continue;
            int maskCount = previewUsage.MaskUses(mask);
            double maskWeight = WaveContentRepetition.EffectiveWeight(1d, previewUsage.MaskMultiplier, maskCount);
            EditorGUILayout.LabelField(new GUIContent($"Mask ({item.DisplayName})", mask),
                new GUIContent($"{maskCount} uses · 1 → {maskWeight:G4}"));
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
    private void RefreshGeometryPreview()
    {
        blueprint.Touch();
        EditorUtility.SetDirty(blueprint);
        message = null;
        plan = GeneratePreview();
        WaveBlueprintBinding.Validate(plan, false, plan.warnings);
        if (previewRoot != null)
        {
            if (WaveBlueprintBinding.Validate(plan, true, allowBudgetPreviewFallback: true).Count == 0)
            {
                previewRoot.GetComponent<WaveComposition>().ConfigurePreview(plan);
                previewWindow?.Invalidate();
            }
            else ReleasePreview();
        }
        Repaint();
    }
    private void ReleasePreview()
    {
        if (previewRoot == null) return;
        if (previewWindow != null && WavePreviewPlayerWindow.ActivePlayer?.Source == previewRoot.GetComponent<Wave>()) previewWindow.Close();
        DestroyImmediate(previewRoot); previewRoot = null; previewWindow = null;
    }
    static string Short(string id) => string.IsNullOrEmpty(id) ? "?" : id.Length > 9 ? id.Substring(0, 9) : id;
    static void DrawErrors(List<string> errors) { foreach (var error in errors) EditorGUILayout.HelpBox(error, MessageType.Error); }

    internal static void DrawBudgetSettings(SerializedObject serialized)
    {
        var enabled = serialized.FindProperty("budgetEnabled");
        EditorGUILayout.PropertyField(enabled);
        using (new EditorGUI.DisabledScope(!enabled.boolValue))
        {
            EditorGUILayout.PropertyField(serialized.FindProperty("minBudget"));
            EditorGUILayout.PropertyField(serialized.FindProperty("maxBudget"));
            EditorGUILayout.PropertyField(serialized.FindProperty("minimumBudgetUtilization"));
            EditorGUILayout.PropertyField(serialized.FindProperty("maximumGenerationAttempts"));
        }
        EditorGUILayout.PropertyField(serialized.FindProperty("selectionWeight"));
    }
}

[CustomEditor(typeof(WaveCompositionBlueprint))]
public sealed class WaveCompositionBlueprintInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var blueprint = (WaveCompositionBlueprint)target;
        EditorGUILayout.LabelField("Blueprint", blueprint.Id ?? "Not initialized");
        serializedObject.Update();
        WaveCompositionBlueprintEditor.DrawBudgetSettings(serializedObject);
        serializedObject.ApplyModifiedProperties();
        EditorGUILayout.HelpBox("Edit cells and groups with the visual matrix editor. Generation never overwrites this asset.", MessageType.Info);
        if (GUILayout.Button("Open Composition Blueprint Editor")) WaveCompositionBlueprintEditor.Open().SetBlueprint(blueprint);
        foreach (var error in blueprint.Validate()) EditorGUILayout.HelpBox(error, MessageType.Warning);
    }
}
