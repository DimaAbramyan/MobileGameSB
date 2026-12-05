using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class SubwaveCatalogEditor : EditorWindow
{
    enum Brush { Paint, Erase, Rectangle, Anchor }
    [SerializeField] SubwaveCatalog catalog;
    [SerializeField] SubwaveDefinition selected;
    [SerializeField] WaveCompositionField referenceField;
    string search = "", message;
    int sizeFilter, statusFilter, sourceIndex;
    GameObject existing;
    Vector2 listScroll, detailScroll, maskScroll;
    Brush brush;
    float zoom = 26;
    Vector2Int? dragStart, dragEnd;
    RectInt viewport;
    bool eraseDrag;
    readonly HashSet<SubwaveDefinition> editedEntries = new();
    [MenuItem("Tools/Waves/Subwave Catalog Editor")]
    public static SubwaveCatalogEditor Open() => GetWindow<SubwaveCatalogEditor>("Subwave Catalog");
    public void SetCatalog(SubwaveCatalog value, SubwaveDefinition definition = null)
    { catalog = value; selected = definition; Repaint(); }
    void OnEnable()
    {
        if (referenceField == null) referenceField = AssetDatabase.LoadAssetAtPath<WaveCompositionField>("Assets/Waves/Compositions/Blueprints/ReferenceField.asset");
        Undo.undoRedoPerformed += Repaint;
    }
    void OnDisable() { Undo.undoRedoPerformed -= Repaint; }
    void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            catalog = (SubwaveCatalog)EditorGUILayout.ObjectField(catalog, typeof(SubwaveCatalog), false);
            if (GUILayout.Button("New Catalog", EditorStyles.toolbarButton)) CreateCatalog();
            if (GUILayout.Button("Validate", EditorStyles.toolbarButton) && catalog != null) ValidateCatalog();
            if (GUILayout.Button("Save", EditorStyles.toolbarButton)) Save();
            if (GUILayout.Button("Undo", EditorStyles.toolbarButton)) Undo.PerformUndo();
            if (GUILayout.Button("Redo", EditorStyles.toolbarButton)) Undo.PerformRedo();
        }
        if (catalog == null) { EditorGUILayout.HelpBox("Create or select a catalog. Adding a source never modifies its prefab. Footprints are painted manually.", MessageType.Info); return; }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(310))) DrawList();
            using (new EditorGUILayout.VerticalScope())
            {
                detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
                if (selected != null)
                {
                    float oldWidth = EditorGUIUtility.labelWidth; EditorGUIUtility.labelWidth = 210;
                    try { DrawSelected(); } finally { EditorGUIUtility.labelWidth = oldWidth; }
                }
                else EditorGUILayout.HelpBox("Select an entry to paint its local footprint.", MessageType.Info);
                EditorGUILayout.EndScrollView();
            }
        }
        if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
    }
    void DrawList()
    {
        search = EditorGUILayout.TextField("Search name / ID", search);
        sizeFilter = EditorGUILayout.Popup("Size", sizeFilter, new[] { "All", "Small", "Medium", "Large" });
        statusFilter = EditorGUILayout.Popup("Status", statusFilter, new[] { "All", "Enabled", "Disabled", "Invalid / incompatible" });
        listScroll = EditorGUILayout.BeginScrollView(listScroll);
        foreach (var d in catalog.Entries)
        {
            if (d == null) { EditorGUILayout.HelpBox("Missing catalog entry", MessageType.Error); continue; }
            if (sizeFilter > 0 && (int)d.SizeCategory != sizeFilter - 1 || statusFilter == 1 && !d.Enabled || statusFilter == 2 && d.Enabled) continue;
            if (!string.IsNullOrEmpty(search) && (d.DisplayName + " " + d.ContentId).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
            var issues = d.Validate(); if (statusFilter == 3 && issues.Count == 0) continue;
            RectInt b = d.MaskBounds;
            if (GUILayout.Toggle(selected == d, d.DisplayName + " · v" + d.ContentVersion + " · " + (d.Enabled ? "Enabled" : "Disabled")
                + "\n" + d.SizeCategory + " · " + b.width + "×" + b.height + " · " + d.FootprintMask.Count + " cells"
                + "\n" + (issues.Count == 0 ? "Compatible" : "Needs attention") + " · " + d.ContentId
                + "\nSource: " + (d.SourcePrefab != null ? d.SourcePrefab.name : "Missing"), "Button", GUILayout.MinHeight(76))) selected = d;
        }
        EditorGUILayout.EndScrollView();
        GUILayout.Label("Add Existing Subwave", EditorStyles.boldLabel);
        existing = (GameObject)EditorGUILayout.ObjectField("Prefab / object", existing, typeof(GameObject), false);
        var sources = existing != null ? existing.GetComponentsInChildren<DirectedEnemySubWave>(true) : Array.Empty<DirectedEnemySubWave>();
        if (sources.Length > 0)
        {
            var names = new string[sources.Length];
            for (int i = 0; i < names.Length; i++) names[i] = AnimationUtility.CalculateTransformPath(sources[i].transform, existing.transform) + " [" + i + "]";
            sourceIndex = EditorGUILayout.Popup("Nested source", Mathf.Clamp(sourceIndex, 0, names.Length - 1), names);
            if (GUILayout.Button("Register Selected Source")) Add(sources[sourceIndex].gameObject);
        }
        else if (existing != null) EditorGUILayout.HelpBox("No DirectedEnemySubWave found in this prefab.", MessageType.Warning);
    }
    void DrawSelected()
    {
        var so = new SerializedObject(selected); so.Update();
        GUILayout.Label("Identity and compatibility", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(so.FindProperty("contentId"));
        EditorGUILayout.PropertyField(so.FindProperty("displayName"), new GUIContent("Display Name / Rename"));
        EditorGUILayout.PropertyField(so.FindProperty("contentVersion"));
        EditorGUILayout.PropertyField(so.FindProperty("sourcePrefab"));
        EditorGUILayout.PropertyField(so.FindProperty("enabledForGeneration"), new GUIContent("Enabled"));
        EditorGUILayout.PropertyField(so.FindProperty("sizeCategory"));
        EditorGUILayout.PropertyField(so.FindProperty("roles"));
        EditorGUILayout.PropertyField(so.FindProperty("maxInstancesPerComposition"));
        EditorGUILayout.PropertyField(so.FindProperty("budgetCost"));
        EditorGUILayout.PropertyField(so.FindProperty("selectionWeight"));
        EditorGUILayout.PropertyField(so.FindProperty("anchor"), new GUIContent("Local Anchor (cell edges)"));
        if (so.ApplyModifiedProperties()) editedEntries.Add(selected);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Duplicate · New ID")) Duplicate();
            if (GUILayout.Button("Remove Entry"))
            { Undo.RecordObject(catalog, "Remove catalog entry"); catalog.Remove(selected); EditorUtility.SetDirty(catalog); selected = null; GUIUtility.ExitGUI(); }
        }
        foreach (var issue in selected.Validate()) EditorGUILayout.HelpBox(issue, MessageType.Warning);
        referenceField = (WaveCompositionField)EditorGUILayout.ObjectField("Bounds-check Field", referenceField, typeof(WaveCompositionField), false);
        if (referenceField != null && selected.Validate().Count == 0)
        {
            var maskBounds = selected.MaskBounds;
            if (maskBounds.width > referenceField.Columns || maskBounds.height > referenceField.Rows)
                EditorGUILayout.HelpBox("Authored footprint exceeds the field.", MessageType.Error);
            else if (!WaveBlueprintGenerator.CatalogBoundsFit(selected, referenceField))
                EditorGUILayout.HelpBox("Check the formation and sprite bounds against the authored footprint. Placement uses the painted cells.", MessageType.Warning);
        }
        GUILayout.Label("Manual Footprint Mask", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Cell coordinates may be negative. Anchor maps the source formation centroid to this point in the mask. No geometry is inferred. Right-drag erases; Rectangle fills on release.", MessageType.None);
        brush = (Brush)GUILayout.Toolbar((int)brush, new[] { "Paint", "Erase", "Rectangle", "Anchor" });
        zoom = EditorGUILayout.Slider("Zoom", zoom, 16, 44);
        if (GUILayout.Button("Clear Mask")) ChangeMask(new List<Vector2Int>());
        var bounds = selected.MaskBounds;
        Vector2 cellSize = referenceField != null ? referenceField.CellSize : WaveCompositionField.DefaultCellSize;
        float cellHeight = zoom * cellSize.y / cellSize.x;
        EditorGUILayout.LabelField("Bounds / occupied",
            $"{bounds.width} × {bounds.height} · {selected.FootprintMask.Count} cells · cell {cellSize.x:0.##} × {cellSize.y:0.##} world units");
        if (!dragStart.HasValue)
        {
            int xmin = Mathf.Min(-4, bounds.xMin - 3), ymin = Mathf.Min(-4, bounds.yMin - 3);
            viewport = new RectInt(xmin, ymin, Mathf.Max(5, bounds.xMax + 3) - xmin, Mathf.Max(5, bounds.yMax + 3) - ymin);
        }
        maskScroll = EditorGUILayout.BeginScrollView(maskScroll, GUILayout.MinHeight(300), GUILayout.MaxHeight(680));
        var rect = GUILayoutUtility.GetRect(viewport.width * zoom, viewport.height * cellHeight, GUILayout.ExpandWidth(false));
        var painted = new HashSet<Vector2Int>(selected.FootprintMask);
        for (int y = viewport.yMin; y < viewport.yMax; y++) for (int x = viewport.xMin; x < viewport.xMax; x++)
        {
            var cell = new Rect(rect.x + (x - viewport.xMin) * zoom, rect.y + (viewport.yMax - y - 1) * cellHeight, zoom - 1, cellHeight - 1);
            EditorGUI.DrawRect(cell, painted.Contains(new Vector2Int(x, y)) ? new Color(.15f, .65f, .8f) : new Color(.18f, .18f, .18f));
            if (zoom >= 24) GUI.Label(cell, x + "," + y, EditorStyles.centeredGreyMiniLabel);
        }
        if (bounds.width > 0 && bounds.height > 0)
        {
            Handles.BeginGUI(); Handles.color = Color.cyan;
            Handles.DrawWireCube(new Vector3(rect.x + (bounds.center.x - viewport.xMin) * zoom, rect.y + (viewport.yMax - bounds.center.y) * cellHeight), new Vector3(bounds.width * zoom, bounds.height * cellHeight)); Handles.EndGUI();
        }
        Vector2 a = new(rect.x + (selected.Anchor.x - viewport.xMin) * zoom, rect.y + (viewport.yMax - selected.Anchor.y) * cellHeight);
        EditorGUI.DrawRect(new Rect(a.x - 7, a.y - 1, 14, 2), Color.yellow); EditorGUI.DrawRect(new Rect(a.x - 1, a.y - 7, 2, 14), Color.yellow);
        if (dragStart.HasValue && dragEnd.HasValue && brush == Brush.Rectangle)
        {
            int x0 = Mathf.Min(dragStart.Value.x, dragEnd.Value.x), y0 = Mathf.Min(dragStart.Value.y, dragEnd.Value.y);
            int x1 = Mathf.Max(dragStart.Value.x, dragEnd.Value.x), y1 = Mathf.Max(dragStart.Value.y, dragEnd.Value.y);
            Handles.BeginGUI(); Handles.color = Color.yellow;
            Handles.DrawWireCube(new Vector3(rect.x + (x0 + x1 + 1 - 2 * viewport.xMin) * zoom / 2, rect.y + (2 * viewport.yMax - y0 - y1 - 1) * cellHeight / 2), new Vector3((x1 - x0 + 1) * zoom, (y1 - y0 + 1) * cellHeight)); Handles.EndGUI();
        }
        HandlePaint(rect, cellHeight);
        EditorGUILayout.EndScrollView();
    }
    void HandlePaint(Rect rect, float cellHeight)
    {
        var e = Event.current;
        var cell = new Vector2Int(viewport.xMin + Mathf.FloorToInt((e.mousePosition.x - rect.x) / zoom), viewport.yMax - 1 - Mathf.FloorToInt((e.mousePosition.y - rect.y) / cellHeight));
        if (e.type == EventType.MouseDown && rect.Contains(e.mousePosition) && (e.button == 0 || e.button == 1))
        {
            Undo.IncrementCurrentGroup(); dragStart = dragEnd = cell; eraseDrag = e.button == 1 || brush == Brush.Erase;
            if (brush == Brush.Anchor)
            {
                Undo.RecordObject(selected, "Move footprint Anchor"); selected.SetGeometry(selected.FootprintMask, cell + new Vector2(.5f, .5f)); EditorUtility.SetDirty(selected); editedEntries.Add(selected);
            }
            else if (brush != Brush.Rectangle) Paint(cell, cell);
            e.Use(); Repaint();
        }
        else if (e.type == EventType.MouseDrag && dragStart.HasValue && rect.Contains(e.mousePosition))
        {
            if (brush != Brush.Rectangle && brush != Brush.Anchor) Paint(dragEnd.Value, cell);
            dragEnd = cell; e.Use(); Repaint();
        }
        else if (e.type == EventType.MouseUp && dragStart.HasValue)
        {
            if (brush == Brush.Rectangle)
            {
                var set = new HashSet<Vector2Int>(selected.FootprintMask);
                for (int y = Mathf.Min(dragStart.Value.y, dragEnd.Value.y); y <= Mathf.Max(dragStart.Value.y, dragEnd.Value.y); y++)
                    for (int x = Mathf.Min(dragStart.Value.x, dragEnd.Value.x); x <= Mathf.Max(dragStart.Value.x, dragEnd.Value.x); x++)
                        if (eraseDrag) set.Remove(new Vector2Int(x, y)); else set.Add(new Vector2Int(x, y));
                ChangeMask(set);
            }
            dragStart = dragEnd = null; e.Use(); Repaint();
        }
    }
    void Paint(Vector2Int from, Vector2Int to)
    {
        var set = new HashSet<Vector2Int>(selected.FootprintMask); int steps = Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y));
        for (int i = 0; i <= steps; i++)
        { var p = Vector2Int.RoundToInt(Vector2.Lerp(from, to, steps == 0 ? 1 : (float)i / steps)); if (eraseDrag) set.Remove(p); else set.Add(p); }
        ChangeMask(set);
    }
    void ChangeMask(IEnumerable<Vector2Int> cells)
    {
        var sorted = new List<Vector2Int>(cells); sorted.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        Undo.RecordObject(selected, "Paint manual footprint"); selected.SetGeometry(sorted, selected.Anchor); EditorUtility.SetDirty(selected); editedEntries.Add(selected);
    }
    void CreateCatalog()
    {
        string path = EditorUtility.SaveFilePanelInProject("New Catalog", "SubwaveCatalog", "asset", "Choose a new path.");
        if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) != null) return;
        catalog = CreateInstance<SubwaveCatalog>(); AssetDatabase.CreateAsset(catalog, path); Undo.RegisterCreatedObjectUndo(catalog, "Create catalog"); AssetDatabase.SaveAssetIfDirty(catalog);
    }
    string EntryPath(string label) => AssetDatabase.GenerateUniqueAssetPath(Path.GetDirectoryName(AssetDatabase.GetAssetPath(catalog)).Replace('\\', '/') + "/" + label + ".asset");
    void Add(GameObject source)
    {
        var definition = CreateInstance<SubwaveDefinition>(); definition.Initialize(source, source.name);
        AssetDatabase.CreateAsset(definition, EntryPath("Subwave")); Undo.RegisterCreatedObjectUndo(definition, "Register subwave");
        Undo.RecordObject(catalog, "Add catalog entry"); catalog.Add(definition); EditorUtility.SetDirty(catalog); selected = definition; editedEntries.Add(definition);
        message = "Entry registered. Paint its footprint manually before generation.";
    }
    void Duplicate()
    {
        var copy = Instantiate(selected); copy.NewIdentity(); AssetDatabase.CreateAsset(copy, EntryPath("Subwave Copy")); Undo.RegisterCreatedObjectUndo(copy, "Duplicate subwave");
        Undo.RecordObject(catalog, "Duplicate catalog entry"); catalog.Add(copy); EditorUtility.SetDirty(catalog); selected = copy; editedEntries.Add(copy);
    }
    void Save()
    {
        if (catalog != null) AssetDatabase.SaveAssetIfDirty(catalog);
        foreach (var d in editedEntries) if (d != null) AssetDatabase.SaveAssetIfDirty(d);
        if (selected != null) AssetDatabase.SaveAssetIfDirty(selected);
        editedEntries.Clear(); message = "Saved catalog and entries edited in this window. Source prefabs were not saved.";
    }
    void ValidateCatalog()
    {
        var issues = catalog.ValidateIdentity(); foreach (var d in catalog.Entries) if (d != null) foreach (string s in d.Validate()) issues.Add(d.DisplayName + ": " + s);
        message = issues.Count == 0 ? "Catalog valid." : string.Join("\n", issues);
    }
}

[CustomEditor(typeof(SubwaveCatalog))]
public sealed class SubwaveCatalogInspector : Editor
{
    public override void OnInspectorGUI()
    { DrawDefaultInspector(); if (GUILayout.Button("Open Subwave Catalog Editor")) SubwaveCatalogEditor.Open().SetCatalog((SubwaveCatalog)target); }
}
