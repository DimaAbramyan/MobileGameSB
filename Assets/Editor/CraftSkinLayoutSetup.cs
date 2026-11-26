using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Repairs only Skin navigation and catalogs; leaves preview, Save and global tabs intact.</summary>
public static class CraftSkinLayoutSetup
{
    [MenuItem("Tools/CraftMenu/Repair Skin Layout")]
    public static void Configure()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Use Edit Mode.");
        var ui = UnityEngine.Object.FindObjectsByType<CraftMaterialCustomization>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
        if (ui.gameObject.scene.path != "Assets/Scenes/NewMainMenu.unity") throw new InvalidOperationException("Open NewMainMenu first.");
        Configure(ui);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
        EditorSceneManager.SaveScene(ui.gameObject.scene);
    }

    public static void Configure(CraftMaterialCustomization ui)
    {
        var pattern = ui.patternCustomization;
        if (pattern == null) throw new InvalidOperationException("Configure the existing pattern controller first.");
        var trail = UnityEngine.Object.FindObjectsByType<CraftTrailCustomization>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(x => x.flow == ui.flow);
        var nav = ui.transform;
        // Keep the middle navigation above the step backgrounds and below modal dialogs.
        Undo.RecordObject(nav, "Keep craft navigation visible");
        var craftView = nav.parent.Find("CraftView");
        if (craftView != null) nav.SetSiblingIndex(craftView.GetSiblingIndex() + (nav.GetSiblingIndex() > craftView.GetSiblingIndex() ? 1 : 0));
        var mainRect = (RectTransform)nav;
        var upper = (RectTransform)ui.channelPanel.parent.parent;
        var lower = (RectTransform)ui.styleScroll.transform.parent;
        Undo.RecordObject(upper, "Fit Skin above middle navigation");
        upper.anchorMin = new Vector2(0, mainRect.anchorMax.y); upper.anchorMax = Vector2.one;
        upper.offsetMin = new Vector2(0, mainRect.offsetMax.y + 12); upper.offsetMax = new Vector2(0, -128);
        Undo.RecordObject(lower, "Fit catalog below middle navigation");
        lower.anchorMin = Vector2.zero; lower.anchorMax = new Vector2(1, mainRect.anchorMin.y);
        lower.offsetMin = Vector2.zero; lower.offsetMax = new Vector2(0, mainRect.offsetMin.y - 12);
        var column = (RectTransform)ui.channelPanel.parent;
        Undo.RecordObject(column, "Fit color column to upper area");
        column.anchorMin = new Vector2(column.anchorMin.x, 0); column.anchorMax = new Vector2(column.anchorMax.x, 1);
        var bottom = column.offsetMin; bottom.y = 0; column.offsetMin = bottom;
        var top = column.offsetMax; top.y = 0; column.offsetMax = top;
        if (craftView != null)
        {
            var view = (RectTransform)craftView;
            Undo.RecordObject(view, "Fit persistent preview above navigation");
            view.anchorMin = new Vector2(0, mainRect.anchorMax.y); view.anchorMax = Vector2.one;
            view.offsetMin = new Vector2(550, mainRect.offsetMax.y + 12); view.offsetMax = new Vector2(0, -128);
            var anchor = view.Find("Preview Clip/ShipPreviewAnchor") as RectTransform;
            if (anchor != null)
            {
                var aspect = anchor.GetComponent<AspectRatioFitter>();
                if (aspect == null) aspect = Undo.AddComponent<AspectRatioFitter>(anchor.gameObject);
                Undo.RecordObject(aspect, "Fit ship preview inside clip");
                aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent; aspect.aspectRatio = 1;
            }
        }
        var extra = nav.Find("Pattern");
        Undo.RecordObject(pattern, "Move Pattern into Skin");
        pattern.patternButton = null;
        if (extra != null) Undo.DestroyObjectImmediate(extra.gameObject);
        var tabs = new[] { nav.Find("Body"), nav.Find("Weapon"), ui.skinButton.transform };
        string[] tabNames = { "Hull", "Weapon", "Skin" };
        for (int i = 0; i < tabs.Length; i++)
        {
            var rect = (RectTransform)tabs[i];
            Undo.RecordObject(rect, "Restore three craft tabs");
            rect.anchorMin = new Vector2(i / 3f, 0); rect.anchorMax = new Vector2((i + 1) / 3f, 1);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = tabs[i].GetComponentInChildren<TMP_Text>(true);
            Undo.RecordObject(label, "Name craft tab"); label.text = tabNames[i];
        }

        var panel = ui.channelPanel;
        var navigation = panel.GetComponent<CraftSkinCategoryNavigation>();
        if (navigation == null) navigation = Undo.AddComponent<CraftSkinCategoryNavigation>(panel.gameObject);
        Undo.RecordObject(navigation, "Configure Skin category navigation");
        navigation.flow = ui.flow; navigation.picker = ui.picker;
        navigation.trails = trail; navigation.materials = ui; navigation.patterns = pattern; navigation.palettePanel = ui.palettePanel;
        navigation.categoryButtons = new[] { panel.Find("Primary").GetComponent<Button>(), panel.Find("Secondary").GetComponent<Button>(),
            panel.Find("Accent").GetComponent<Button>(), trail.trailButton, ui.effectColorButton, pattern.patternColorButton };
        navigation.indicators = new Image[6]; navigation.selectionOutlines = new Outline[6];
        string[] categories = { "Primary", "Secondary", "Accent", "Trail", "Material", "Pattern" };
        for (int i = 0; i < 6; i++)
        {
            var button = navigation.categoryButtons[i];
            Undo.RecordObject(button.gameObject, "Skin category");
            button.gameObject.SetActive(true); // None/Matte hide the palette, never the category.
            Undo.RecordObject(button.transform, "Order Skin categories"); button.transform.SetSiblingIndex(i);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            Undo.RecordObject(label, "Label Skin category");
            label.text = categories[i]; label.fontSize = 32; label.enableAutoSizing = true; label.fontSizeMin = 22; label.fontSizeMax = 32;
            label.alignment = TextAlignmentOptions.Center; label.textWrappingMode = TextWrappingModes.NoWrap; label.margin = Vector4.zero;
            if (label.transform.parent != button.transform) Undo.SetTransformParent(label.transform, button.transform, "Place category title");
            Stretch(label.rectTransform, new Vector2(4, 3), new Vector2(-4, 0));
            label.rectTransform.anchorMax = new Vector2(1, .3f);
            var indicator = button.transform.Find("Image").GetComponent<Image>();
            navigation.indicators[i] = indicator;
            Undo.RecordObject(indicator, "Skin indicator"); indicator.preserveAspect = true; indicator.raycastTarget = false;
            var r = indicator.rectTransform;
            Undo.RecordObject(r, "Place Skin indicator"); r.anchorMin = r.anchorMax = new Vector2(.5f, .62f);
            r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(96, 96);
            // Use the existing button background and palette; give keyboard/touch selection an outline.
            var graphic = button.GetComponent<Image>();
            if (graphic != null)
            {
                Undo.RecordObject(graphic, "Skin tile background"); graphic.enabled = true;
                graphic.color = new Color(.1f, .12f, .17f, 1);
                Undo.RecordObject(button, "Skin button target"); button.targetGraphic = graphic;
            }
            var outline = button.GetComponent<Outline>();
            if (outline == null) outline = Undo.AddComponent<Outline>(button.gameObject);
            Undo.RecordObject(outline, "Skin selection outline"); outline.effectColor = new Color(.35f, .8f, 1, 1); outline.effectDistance = new Vector2(3, 3);
            outline.enabled = i == (int)ui.picker.SelectedChannel;
            navigation.selectionOutlines[i] = outline;
        }
        var grid = panel.GetComponent<GridLayoutGroup>();
        Undo.RecordObject(grid, "Skin categories 3 by 2"); grid.padding = new RectOffset(); grid.spacing = new Vector2(8, 8);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3;
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft; grid.startAxis = GridLayoutGroup.Axis.Horizontal; grid.childAlignment = TextAnchor.UpperLeft;
        Undo.RecordObject(panel, "Anchor Skin categories above palette");
        panel.anchorMin = new Vector2(0, 1); panel.anchorMax = Vector2.one; panel.pivot = new Vector2(.5f, 1);
        panel.offsetMin = new Vector2(0, -364); panel.offsetMax = Vector2.zero;
        Undo.RecordObject(ui.palettePanel, "Palette below categories");
        ui.palettePanel.anchorMin = Vector2.zero; ui.palettePanel.anchorMax = Vector2.one;
        ui.palettePanel.offsetMin = Vector2.zero; ui.palettePanel.offsetMax = new Vector2(0, -376);
        navigation.RefreshLayout();
        navigation.Refresh();
        EditorUtility.SetDirty(navigation);

        var title = ui.styleScroll.transform.Find("Selected Customization");
        if (title != null) Undo.DestroyObjectImmediate(title.gameObject);
        Undo.RecordObject(ui.styleScroll.viewport, "Restore full catalog viewport");
        ui.styleScroll.viewport.offsetMin = new Vector2(-3, 0); ui.styleScroll.viewport.offsetMax = Vector2.zero;
        Undo.RecordObject(ui.styleScroll, "Restore catalog scroll");
        ui.styleScroll.horizontal = false; ui.styleScroll.vertical = true; ui.styleScroll.movementType = ScrollRect.MovementType.Elastic;
        foreach (var root in new[] { ui.presetContent, ui.trailContent, ui.materialContent, pattern.patternContent }) RestoreCatalog(root);
        EditorUtility.SetDirty(pattern);
    }

    private static void RestoreCatalog(RectTransform content)
    {
        // Git HEAD NewMainMenu: Content grid 428x428, zero spacing/padding, Flexible, upper-left.
        var forced = content.GetComponent<CraftCatalogGridLayout>();
        if (forced != null) Undo.DestroyObjectImmediate(forced);
        var fitter = content.GetComponent<ContentSizeFitter>();
        if (fitter != null) Undo.DestroyObjectImmediate(fitter);
        var grid = content.GetComponent<GridLayoutGroup>();
        Undo.RecordObject(grid, "Restore original Craft card layout");
        grid.cellSize = new Vector2(428, 428); grid.spacing = Vector2.zero; grid.padding = new RectOffset();
        grid.constraint = GridLayoutGroup.Constraint.Flexible; grid.constraintCount = 2;
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft; grid.startAxis = GridLayoutGroup.Axis.Horizontal; grid.childAlignment = TextAnchor.UpperLeft;
        var autoSize = content.GetComponent<ScrollContentAutoSize>();
        if (autoSize == null) autoSize = Undo.AddComponent<ScrollContentAutoSize>(content.gameObject);
        var fields = new SerializedObject(autoSize); fields.FindProperty("contentRect").objectReferenceValue = content; fields.ApplyModifiedProperties();
        foreach (var card in content.GetComponentsInChildren<CraftUIButton>(true))
        {
            // Restore only geometry/label visibility from the existing prefab, retaining data and event references.
            foreach (var rect in card.GetComponentsInChildren<RectTransform>(true))
            {
                if (rect == card.transform) continue;
                var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
                if (source == null) continue;
                Undo.RecordObject(rect, "Restore original card geometry");
                rect.anchorMin = source.anchorMin; rect.anchorMax = source.anchorMax; rect.pivot = source.pivot;
                rect.sizeDelta = source.sizeDelta; rect.anchoredPosition = source.anchoredPosition; rect.localScale = source.localScale;
            }
            foreach (var label in card.GetComponentsInChildren<TMP_Text>(true))
            {
                Undo.RecordObject(label.gameObject, "Show card title"); label.gameObject.SetActive(true);
                if (label.transform.parent != card.transform)
                { Undo.RecordObject(label.transform.parent.gameObject, "Show card title background"); label.transform.parent.gameObject.SetActive(true); }
            }
        }
        LayoutRebuilder.MarkLayoutForRebuild(content);
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
    {
        Undo.RecordObject(rect, "Fit category label");
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = min; rect.offsetMax = max;
    }
}
