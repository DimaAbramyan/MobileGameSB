using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ShipSurfaceSetup
{
    public const string Folder = "Assets/Config/ShipSurfaces";
    public const string CatalogPath = Folder + "/ShipSurfaceCatalog.asset";

    [MenuItem("Tools/Ship Surfaces/Configure CraftMenu")]
    public static void Configure()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Use Edit Mode.");
        EnsureFolder(Folder);
        string[] ids = { "matte", "metallic", "satin", "pearlescent", "holographic", "emissive" };
        string[] names = { "Matte", "Metallic", "Satin", "Pearlescent", "Holographic", "Emissive" };
        float[] intensities = { 0, .8f, .7f, .75f, .8f, .85f };
        var catalog = AssetDatabase.LoadAssetAtPath<ShipSurfaceCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<ShipSurfaceCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        catalog.materials = new ShipSurfaceDefinition[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            string path = Folder + "/" + names[i] + ".asset";
            var definition = AssetDatabase.LoadAssetAtPath<ShipSurfaceDefinition>(path);
            if (definition == null)
            {
                definition = ScriptableObject.CreateInstance<ShipSurfaceDefinition>();
                definition.id = ids[i]; definition.displayName = names[i]; definition.effect = (ShipSurfaceEffect)i;
                definition.intensity = intensities[i]; definition.animationSpeed = .7f; definition.pixelScale = 64;
                AssetDatabase.CreateAsset(definition, path);
            }
            catalog.materials[i] = definition;
        }
        EditorUtility.SetDirty(catalog);
        foreach (string guid in AssetDatabase.FindAssets("t:HullContentDefinition"))
        {
            var hull = AssetDatabase.LoadAssetAtPath<HullContentDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            Undo.RecordObject(hull, "Assign ship surface catalog");
            hull.surfaceCatalog = catalog; EditorUtility.SetDirty(hull);
        }
        var trail = UnityEngine.Object.FindObjectsByType<CraftTrailCustomization>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
        var scene = trail.gameObject.scene;
        if (scene.path != "Assets/Scenes/NewMainMenu.unity") throw new Exception("Open NewMainMenu before setup.");
        var nav = trail.transform.root.Find("ScreenRoot/CraftMenu/Navigation");
        var ui = nav.GetComponent<CraftMaterialCustomization>();
        if (ui == null) ui = Undo.AddComponent<CraftMaterialCustomization>(nav.gameObject);
        var oldComponent = trail.GetComponent<CraftMaterialCustomization>();
        if (oldComponent != null) Undo.DestroyObjectImmediate(oldComponent);
        Undo.RecordObject(ui, "Configure material selection");
        ui.flow = trail.flow; ui.picker = trail.picker; ui.catalog = catalog;
        ui.styleScroll = trail.styleScroll; ui.presetContent = trail.presetContent; ui.trailContent = trail.trailContent;
        var serializedTrail = new SerializedObject(trail);
        ui.cardPrefab = (CraftUIButton)serializedTrail.FindProperty("styleCardPrefab").objectReferenceValue;
        ui.cardColorStyle = (CraftUIButton)serializedTrail.FindProperty("styleCardColorStyle").objectReferenceValue;
        var content = trail.trailContent.parent.Find("Surface Materials") as RectTransform;
        if (content == null)
        {
            content = UnityEngine.Object.Instantiate(trail.trailContent, trail.trailContent.parent);
            content.name = "Surface Materials";
            Undo.RegisterCreatedObjectUndo(content.gameObject, "Add material catalog content");
        }
        content.gameObject.SetActive(false); ui.materialContent = content;
        var skin = nav.Find("Button (2)").GetComponent<Button>();
        // Preserve the user's navigation layout. Material belongs to the side panel only.
        ui.materialButton = null;
        ui.skinButton = skin;
        var channel = trail.trailButton.transform.parent as RectTransform;
        ui.channelPanel = channel;
        ui.palettePanel = channel.parent.Find("Down") as RectTransform;
        var effect = channel.Find("Material Effect Color")?.GetComponent<Button>();
        if (effect == null)
        {
            effect = UnityEngine.Object.Instantiate(trail.trailButton, channel);
            effect.name = "Material Effect Color"; effect.onClick = new Button.ButtonClickedEvent();
            Undo.RegisterCreatedObjectUndo(effect.gameObject, "Add material color channel");
            var rect = (RectTransform)effect.transform;
            rect.anchoredPosition += Vector2.down * 104.1f;
            var text = effect.GetComponentInChildren<TMP_Text>();
            text.text = "Material"; text.enableAutoSizing = true; text.fontSizeMin = 32; text.fontSizeMax = 60;
        }
        var effectLabel = effect.GetComponentInChildren<TMP_Text>();
        Undo.RecordObject(effectLabel, "Label side material selector");
        effectLabel.text = "Material";
        ui.effectColorButton = effect;
        ui.effectColorImage = effect.transform.Find("Image").GetComponent<Image>();
        effect.gameObject.SetActive(true);
        serializedTrail.FindProperty("materialCustomization").objectReferenceValue = ui;
        serializedTrail.ApplyModifiedProperties();
        EditorUtility.SetDirty(ui);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Debug.Log("Ship surface materials and CraftMenu bindings configured.");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/'); EnsureFolder(path.Substring(0, slash));
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
