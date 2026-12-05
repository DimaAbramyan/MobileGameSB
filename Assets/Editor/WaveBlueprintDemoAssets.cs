using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WaveBlueprintDemoAssets
{
    public const string Folder = "Assets/Waves/Compositions/Blueprints";
    public static GameObject Source(int index) => AssetDatabase.LoadAssetAtPath<GameObject>(FlanksRegression.DemoPath).GetComponent<Wave>().ScheduledSubWaves[index].SubWavePrefab;
    public static void PaintRect(WaveCompositionBlueprint blueprint, int x, int y, int width, int height, WaveBlueprintCellType type, string group = null)
    { for (int yy = y; yy < y + height; yy++) for (int xx = x; xx < x + width; xx++) blueprint.SetCell(yy * blueprint.Field.Columns + xx, type, group); }
    public static List<int> RectCells(int x, int y, int width, int height, int columns = WaveCompositionField.DefaultColumns)
    { var cells = new List<int>(); for (int yy = y; yy < y + height; yy++) for (int xx = x; xx < x + width; xx++) cells.Add(yy * columns + xx); return cells; }
    internal static List<int> ManualSlotCells(int slot, int columns)
        => slot == 2 ? RectCells(3, 9, 4, 4, columns) : RectCells(slot * 6, 14, 4, 4, columns);
    public static WaveBlueprintMask RectangleMask(int width = 4, int height = 4)
    {
        var cells = new Vector2Int[width * height];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) cells[y * width + x] = new Vector2Int(x, y);
        return new WaveBlueprintMask { id = "Prototype " + width + "x" + height + " (not formation inference)", cells = cells };
    }
    static void Fill(WaveBlueprintFillSettings settings, GameObject source, float min, float max)
    {
        settings.masks.Add(RectangleMask()); settings.maxSubwaves = settings.minSubwaves = 1;
        settings.allowPartial = false; settings.source = source; settings.spawnTime = new WaveBlueprintSpawnRange(min, max);
    }
    public static WaveCompositionBlueprint Flanks(WaveCompositionField field)
    {
        var b = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); b.Initialize(field);
        var a = b.AddGroup("Group A · Left"); PaintRect(b, 0, 11, 4, 9, WaveBlueprintCellType.Linked, a.id); Fill(a.settings, Source(0), 0, 6);
        var c = b.AddGroup("Group B · Right"); PaintRect(b, 6, 11, 4, 9, WaveBlueprintCellType.Linked, c.id); Fill(c.settings, Source(2), 3, 9);
        PaintRect(b, 3, 1, 4, 9, WaveBlueprintCellType.Free); Fill(b.FreeSettings, Source(1), 0, 12); return b;
    }
    public static WaveCompositionBlueprint Center(WaveCompositionField field)
    {
        var b = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); b.Initialize(field);
        var g = b.AddGroup("Center Threat"); PaintRect(b, 3, 11, 4, 9, WaveBlueprintCellType.Linked, g.id); Fill(g.settings, Source(1), 0, 2);
        PaintRect(b, 0, 1, 4, 9, WaveBlueprintCellType.Free); PaintRect(b, 6, 1, 4, 9, WaveBlueprintCellType.Free);
        Fill(b.FreeSettings, Source(0), 4, 10); b.FreeSettings.maxSubwaves = 2; return b;
    }
    public static WaveCompositionBlueprint Manual(WaveCompositionField field, bool exactTimes = false)
    {
        var b = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); b.Initialize(field);
        var g = b.AddGroup("Group A · Manual"); g.mode = WaveBlueprintPartitionMode.ManualPartition;
        g.settings.spawnTime = new WaveBlueprintSpawnRange(0, 6); g.settings.maxSubwaves = 3;
        PaintRect(b, 0, 9, field.Columns, 10, WaveBlueprintCellType.Linked, g.id);
        for (int i = 0; i < 3; i++)
        {
            var sub = b.AddSubgroup(g); sub.id = "A" + (i + 1); sub.cells = ManualSlotCells(i, field.Columns);
            sub.anchor = WaveBlueprintGeometry.Anchor(sub.cells, field.Columns); sub.inheritTime = false;
            sub.spawnTime = new WaveBlueprintSpawnRange(i * 2, exactTimes ? i * 2 : (i + 1) * 2); sub.source = Source(i);
        }
        return b;
    }
    public static object Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Idle, compiled Edit Mode required.");
        if (PrefabStageUtility.GetCurrentPrefabStage() != null) throw new InvalidOperationException("Close Prefab Stage before building demo assets.");
        string[] names = { "ReferenceField", "Empty", "FlanksGroups", "CenterThreat", "ManualSubgroups" };
        foreach (string name in names) if (AssetDatabase.LoadMainAssetAtPath(Folder + "/" + name + ".asset") != null)
            throw new InvalidOperationException("Refusing to overwrite existing demo asset: " + name);
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Waves/Compositions", "Blueprints");
        var field = ScriptableObject.CreateInstance<WaveCompositionField>(); AssetDatabase.CreateAsset(field, Folder + "/ReferenceField.asset");
        var empty = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); empty.Initialize(field);
        var blueprints = new[] { empty, Flanks(field), Center(field), Manual(field) };
        var paths = new List<string>();
        for (int i = 0; i < blueprints.Length; i++)
        {
            var errors = blueprints[i].Validate(); if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
            string path = Folder + "/" + names[i + 1] + ".asset";
            AssetDatabase.CreateAsset(blueprints[i], path); AssetDatabase.SaveAssetIfDirty(blueprints[i]); paths.Add(path);
        }
        AssetDatabase.SaveAssetIfDirty(field);
        return new { paths, columns = field.Columns, rows = field.Rows, size = field.Bounds.size.ToString("F6") };
    }
}
