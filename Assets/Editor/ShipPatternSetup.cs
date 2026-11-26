using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ShipPatternSetup
{
    public const string Folder = "Assets/Config/ShipPatterns";
    public const string CatalogPath = Folder + "/ShipPatternCatalog.asset";
    [MenuItem("Tools/Ship Patterns/Configure CraftMenu")]
    public static void Configure()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Use Edit Mode.");
        var ui = UnityEngine.Object.FindObjectsByType<CraftMaterialCustomization>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
        if (ui.gameObject.scene.path != "Assets/Scenes/NewMainMenu.unity") throw new Exception("Open NewMainMenu first.");
        EnsureFolder(Folder);
        var catalog = AssetDatabase.LoadAssetAtPath<ShipPatternCatalog>(CatalogPath);
        bool newCatalog = catalog == null;
        if (newCatalog) { catalog = ScriptableObject.CreateInstance<ShipPatternCatalog>(); AssetDatabase.CreateAsset(catalog, CatalogPath); }
        string[] ids = { "none", "stripes", "diagonal-stripes", "hexagonal", "camouflage", "circuit" };
        string[] names = { "None", "Stripes", "Diagonal Stripes", "Hexagonal", "Camouflage", "Circuit" };
        var definitions = new List<ShipPatternDefinition>();
        for (int i = 0; i < ids.Length; i++)
        {
            string path = Folder + "/" + ids[i] + ".asset";
            var definition = AssetDatabase.LoadAssetAtPath<ShipPatternDefinition>(path);
            if (definition == null)
            {
                definition = ScriptableObject.CreateInstance<ShipPatternDefinition>();
                definition.id = ids[i]; definition.displayName = names[i]; definition.opacity = .65f; definition.pixelScale = 1;
                AssetDatabase.CreateAsset(definition, path);
            }
            string maskPath = Folder + "/" + ids[i] + ".png";
            if (!File.Exists(maskPath)) CreateMask(maskPath, i);
            definition.mask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
            definition.thumbnail = AssetDatabase.LoadAssetAtPath<Sprite>(maskPath);
            if (i == 0)
            {
                string previewPath = Folder + "/none-preview.png";
                if (!File.Exists(previewPath)) CreateMask(previewPath, -1);
                definition.thumbnail = AssetDatabase.LoadAssetAtPath<Sprite>(previewPath);
            }
            EditorUtility.SetDirty(definition); definitions.Add(definition);
        }
        if (newCatalog || catalog.patterns.Length == 0) catalog.patterns = definitions.ToArray();
        EditorUtility.SetDirty(catalog);
        foreach (var guid in AssetDatabase.FindAssets("t:HullContentDefinition"))
        {
            var hull = AssetDatabase.LoadAssetAtPath<HullContentDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            Undo.RecordObject(hull, "Assign pattern catalog"); hull.patternCatalog = catalog; EditorUtility.SetDirty(hull);
        }
        var pattern = ui.GetComponent<CraftPatternCustomization>();
        if (pattern == null) pattern = Undo.AddComponent<CraftPatternCustomization>(ui.gameObject);
        Undo.RecordObject(pattern, "Configure patterns"); Undo.RecordObject(ui, "Connect pattern navigation");
        pattern.flow = ui.flow; pattern.picker = ui.picker; pattern.catalog = catalog; pattern.materials = ui;
        ui.patternCustomization = pattern;
        var content = ui.materialContent.parent.Find("Patterns") as RectTransform;
        if (content == null) { content = UnityEngine.Object.Instantiate(ui.materialContent, ui.materialContent.parent); content.name = "Patterns"; Undo.RegisterCreatedObjectUndo(content.gameObject, "Add pattern catalog"); }
        pattern.patternContent = content; content.gameObject.SetActive(false);
        var color = ui.channelPanel.Find("Pattern Color")?.GetComponent<Button>();
        if (color == null)
        {
            color = UnityEngine.Object.Instantiate(ui.effectColorButton, ui.channelPanel);
            color.name = "Pattern Color"; color.onClick = new Button.ButtonClickedEvent();
            Undo.RegisterCreatedObjectUndo(color.gameObject, "Add Pattern category");
        }
        pattern.patternColorButton = color;
        pattern.patternColorImage = color.transform.Find("Image").GetComponent<Image>();
        CraftSkinLayoutSetup.Configure(ui);
        EditorUtility.SetDirty(pattern); EditorUtility.SetDirty(ui);
        AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(ui.gameObject.scene); EditorSceneManager.SaveScene(ui.gameObject.scene);
    }
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/'); EnsureFolder(path.Substring(0, slash)); AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
    private static void CreateMask(string path, int kind)
    {
        int width = kind == 3 ? 48 : 32, height = kind == 3 ? 56 : 32;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                bool on = kind == -1 ? Mathf.Abs(x - y) < 2 || Mathf.Abs(x + y - 31) < 2
                    : kind == 1 ? y % 8 < 2 : kind == 2 ? (x + y) % 8 < 2
                    : kind == 3 ? HexEdge(x, y) : kind == 4 ? Camo(x, y)
                    : kind == 5 && ((x % 16 < 2 && y % 16 < 12) || (y % 16 >= 10 && y % 16 < 12 && x % 16 < 12)
                        || Mathf.Abs(new Vector2(x % 16 - 11, y % 16 - 11).magnitude - 2) < .7f);
                texture.SetPixel(x, y, on ? Color.white : Color.black);
            }
            texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG());
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
        importer.filterMode = FilterMode.Point; importer.mipmapEnabled = false; importer.wrapMode = TextureWrapMode.Repeat;
        importer.textureCompression = TextureImporterCompression.Uncompressed; importer.sRGBTexture = false; importer.SaveAndReimport();
    }
    private static bool HexEdge(int x, int y)
    {
        var p = new Vector2(x + .5f, y + .5f);
        for (int col = -1; col < 5; col++) for (int row = -1; row < 5; row++)
        {
            var center = new Vector2(col * 12, row * 14 + ((col & 1) * 7));
            for (int side = 0; side < 6; side++)
            {
                float a = side * Mathf.PI / 3, b = (side + 1) * Mathf.PI / 3;
                var start = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 8;
                var end = center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * 8;
                var edge = end - start; float t = Mathf.Clamp01(Vector2.Dot(p - start, edge) / edge.sqrMagnitude);
                if ((p - start - edge * t).sqrMagnitude < .45f) return true;
            }
        }
        return false;
    }
    private static bool Camo(int x, int y)
    {
        Vector2[] seeds = { new(4,7), new(17,9), new(25,25), new(4,26), new(29,3) };
        int nearest = 0; float distance = float.MaxValue;
        for (int i = 0; i < seeds.Length; i++)
        {
            float dx = Mathf.Abs(x - seeds[i].x), dy = Mathf.Abs(y - seeds[i].y);
            dx = Mathf.Min(dx, 32 - dx); dy = Mathf.Min(dy, 32 - dy);
            float value = dx * dx + dy * dy;
            if (value < distance) { distance = value; nearest = i; }
        }
        return nearest % 2 == 0;
    }
}
