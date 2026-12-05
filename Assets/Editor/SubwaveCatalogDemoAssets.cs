using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SubwaveCatalogDemoAssets
{
    public const string Folder = "Assets/Waves/Compositions/CatalogDemo";
    public static WaveCompositionField Field => AssetDatabase.LoadAssetAtPath<WaveCompositionField>(WaveBlueprintDemoAssets.Folder + "/ReferenceField.asset");
    public static SubwaveCatalog Catalog => AssetDatabase.LoadAssetAtPath<SubwaveCatalog>(Folder + "/Catalog.asset");
    public static List<Vector2Int> Rectangle(int x, int y, int width, int height)
    {
        var cells = new List<Vector2Int>();
        for (int yy = y; yy < y + height; yy++) for (int xx = x; xx < x + width; xx++) cells.Add(new Vector2Int(xx, yy));
        return cells;
    }
    public static SubwaveDefinition Definition(GameObject source, string name, string id, SubwaveSizeCategory size,
        IEnumerable<Vector2Int> mask, Vector2 anchor)
    {
        var d = ScriptableObject.CreateInstance<SubwaveDefinition>(); d.Initialize(source, name); d.SetGeometry(mask, anchor);
        var so = new SerializedObject(d); so.FindProperty("contentId").stringValue = id;
        so.FindProperty("sizeCategory").enumValueIndex = (int)size; so.ApplyModifiedPropertiesWithoutUndo(); return d;
    }
    static GameObject Source(string path, string child) => AssetDatabase.LoadAssetAtPath<GameObject>(path).transform.Find(child).gameObject;
    public static WaveCompositionBlueprint Manual(SubwaveCatalog catalog, bool fixedSources = false)
    {
        var b = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); b.Initialize(Field); b.UseCatalog(catalog);
        var g = b.AddGroup("Manual catalog slots"); g.id = "manual"; g.mode = WaveBlueprintPartitionMode.ManualPartition;
        g.settings.minSubwaves = g.settings.maxSubwaves = 3; g.settings.allowPartial = false;
        g.settings.allowedSizes = SubwaveSizeCategories.Small;
        WaveBlueprintDemoAssets.PaintRect(b, 0, 9, b.Field.Columns, 10, WaveBlueprintCellType.Linked, g.id);
        for (int i = 0; i < 3; i++)
        {
            var sub = b.AddSubgroup(g); sub.id = "slot-" + i; sub.cells = WaveBlueprintDemoAssets.ManualSlotCells(i, b.Field.Columns);
            sub.anchor = WaveBlueprintGeometry.Anchor(sub.cells, b.Field.Columns); sub.inheritTime = false; sub.spawnTime = new WaveBlueprintSpawnRange(i * 2, i * 2);
            if (fixedSources) { sub.selectionMode = SubwaveSelectionMode.FixedSource; sub.fixedSource = catalog.Entries[0]; }
        }
        return b;
    }
    public static WaveCompositionBlueprint Auto(SubwaveCatalog catalog, bool free)
    {
        var b = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); b.Initialize(Field); b.UseCatalog(catalog);
        var g = b.AddGroup("Linked real footprints"); g.id = "linked";
        g.settings.minSubwaves = 2; g.settings.maxSubwaves = 3; g.settings.allowPartial = false;
        g.settings.allowedSizes = SubwaveSizeCategories.Small | SubwaveSizeCategories.Medium;
        WaveBlueprintDemoAssets.PaintRect(b, 0, 12, b.Field.Columns, 8, WaveBlueprintCellType.Linked, g.id);
        if (free)
        {
            WaveBlueprintDemoAssets.PaintRect(b, 0, 4, 4, 7, WaveBlueprintCellType.Free);
            WaveBlueprintDemoAssets.PaintRect(b, 6, 4, 4, 7, WaveBlueprintCellType.Free);
            b.FreeSettings.minSubwaves = 1; b.FreeSettings.maxSubwaves = 2; b.FreeSettings.allowPartial = false;
            b.FreeSettings.spawnTime = new WaveBlueprintSpawnRange(3, 8); b.FreeSettings.allowedSizes = SubwaveSizeCategories.Small;
        }
        return b;
    }
    public static object Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Idle compiled Edit Mode with no Prefab Stage required.");
        if (AssetDatabase.IsValidFolder(Folder)) throw new InvalidOperationException("Demo folder exists; refusing to overwrite user assets.");
        AssetDatabase.CreateFolder("Assets/Waves/Compositions", "CatalogDemo");
        var catalog = ScriptableObject.CreateInstance<SubwaveCatalog>(); AssetDatabase.CreateAsset(catalog, Folder + "/Catalog.asset");
        var l = Rectangle(0, 0, 4, 4); l.AddRange(Rectangle(4, 0, 2, 2));
        var t = Rectangle(2, 0, 4, 4); t.AddRange(Rectangle(0, 4, 8, 2));
        // Explicit author choices for the demo, not measurements or automatically generated footprints.
        var definitions = new[] {
            Definition(WaveBlueprintDemoAssets.Source(0), "Compact · Left fan", "demo-compact-left", SubwaveSizeCategory.Small, Rectangle(0,0,4,4), new Vector2(2,2)),
            Definition(WaveBlueprintDemoAssets.Source(1), "Compact · Center attack", "demo-compact-center", SubwaveSizeCategory.Small, Rectangle(0,0,4,4), new Vector2(2,2)),
            Definition(WaveBlueprintDemoAssets.Source(2), "Compact · Extreme attack", "demo-compact-extreme", SubwaveSizeCategory.Small, Rectangle(0,0,4,4), new Vector2(2,2)),
            Definition(Source("Assets/Waves/2/2_4_extrime.prefab", "SubWave_1"), "Horizontal pair", "demo-horizontal", SubwaveSizeCategory.Medium, Rectangle(-3,-2,6,4), Vector2.zero),
            Definition(Source("Assets/Waves/2/1_4.prefab", "GameObject"), "Tall formation · 19 enemies", "demo-tall", SubwaveSizeCategory.Large, Rectangle(0,0,7,10), new Vector2(3.5f,5)),
            Definition(Source("Assets/Waves/0_0_normal.prefab", "SubWave_1"), "Wide formation · 32 enemies", "demo-wide", SubwaveSizeCategory.Large, Rectangle(0,0,12,6), new Vector2(6,3)),
            Definition(WaveBlueprintDemoAssets.Source(0), "L · authored reserve", "demo-l", SubwaveSizeCategory.Medium, l, new Vector2(2,2)),
            Definition(WaveBlueprintDemoAssets.Source(2), "T · authored reserve", "demo-t", SubwaveSizeCategory.Medium, t, new Vector2(4,2))
        };
        var diagnostics = new List<string>();
        foreach (var d in definitions)
        {
            var issues = d.Validate(); if (!WaveBlueprintGenerator.CatalogBoundsFit(d, Field)) issues.Add("Static bounds do not fit author mask.");
            if (issues.Count > 0) diagnostics.Add(d.DisplayName + ": " + string.Join("; ", issues));
            AssetDatabase.CreateAsset(d, Folder + "/" + d.ContentId + ".asset"); catalog.Add(d); AssetDatabase.SaveAssetIfDirty(d);
        }
        EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssetIfDirty(catalog);
        var a = Manual(catalog); var b = Auto(catalog, false); var c = Auto(catalog, true);
        var dFixed = Manual(catalog, true); var e = Manual(catalog, true); var reject = Manual(catalog, true);
        reject.Groups[0].subgroups[0].fixedSource = definitions[5]; reject.Groups[0].settings.allowedSizes = SubwaveSizeCategories.All;
        var blueprints = new[] { a, b, c, dFixed, e, reject };
        var names = new[] { "A-ManualAutoSelect", "B-LinkedAuto", "C-LinkedAndFree", "D-FixedSource", "E-DuplicateDelayed", "D-RejectTooLarge" };
        foreach (var sub in dFixed.Groups[0].subgroups) sub.spawnTime = new WaveBlueprintSpawnRange(0, 0);
        for (int i = 0; i < blueprints.Length; i++)
        {
            string path = Folder + "/" + names[i] + ".asset"; AssetDatabase.CreateAsset(blueprints[i], path); AssetDatabase.SaveAssetIfDirty(blueprints[i]);
            var plan = WaveBlueprintGenerator.Generate(blueprints[i], 12345);
            diagnostics.Add(names[i] + ": " + plan.placements.Count + " placements; " + string.Join("; ", plan.errors));
        }
        return new { entries = definitions.Length, diagnostics };
    }
}
