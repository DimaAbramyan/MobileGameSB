using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class CraftSkinStructureTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    Scene scene;
    bool opened;
    Component ui;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Field(object o, string n) => o.GetType().GetField(n, F).GetValue(o);
    static string Label(Transform t)
    {
        var label = t.GetComponentsInChildren<Component>(true).First(c => c.GetType().Name == "TextMeshProUGUI");
        return (string)label.GetType().GetProperty("text").GetValue(label);
    }
    [SetUp] public void OpenScene()
    {
        scene = SceneManager.GetSceneByPath("Assets/Scenes/NewMainMenu.unity");
        opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/NewMainMenu.unity", OpenSceneMode.Additive);
        ui = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren(T("CraftMaterialCustomization"), true)).Single();
    }
    [TearDown] public void CloseScene() { if (opened) EditorSceneManager.CloseScene(scene, true); }

    [Test] public void MainNavigationHasExactlyHullWeaponSkinInTheMiddle()
    {
        var labels = ui.transform.Cast<Transform>().Select(t => Label(t)).ToArray();
        CollectionAssert.AreEqual(new[] { "Hull", "Weapon", "Skin" }, labels);
        Assert.That(((RectTransform)ui.transform).anchorMin.y, Is.EqualTo(.5f));
        Assert.That(Field(Field(ui,"patternCustomization"), "patternButton"), Is.Null);
        Assert.That(ui.transform.GetSiblingIndex(), Is.GreaterThan(ui.transform.parent.Find("CraftView").GetSiblingIndex()));
        Assert.That(ui.transform.GetSiblingIndex(), Is.LessThan(ui.transform.parent.Find("Craft Save Dialog").GetSiblingIndex()));
    }
    [Test] public void SkinHasExactlySixOrderedCategoriesAndOneSharedPalette()
    {
        var panel = (RectTransform)Field(ui, "channelPanel");
        var navigation = panel.GetComponent(T("CraftSkinCategoryNavigation"));
        Assert.That(navigation, Is.Not.Null);
        Assert.That(panel.childCount, Is.EqualTo(6));
        var labels = panel.Cast<Transform>().Select(t => Label(t)).ToArray();
        CollectionAssert.AreEqual(new[] { "Primary", "Secondary", "Accent", "Trail", "Material", "Pattern" }, labels);
        var grid = panel.GetComponent<GridLayoutGroup>();
        Assert.That(grid.constraint, Is.EqualTo(GridLayoutGroup.Constraint.FixedColumnCount));
        Assert.That(grid.constraintCount, Is.EqualTo(3));
        Assert.That(grid.cellSize.x, Is.EqualTo(grid.cellSize.y));
        Assert.That(Field(navigation,"palettePanel"), Is.SameAs(Field(ui,"palettePanel")));
        foreach (Transform tile in panel) Assert.That(tile.gameObject.activeSelf, Is.True, tile.name);
    }
    [Test] public void AllCatalogsUseOriginalFlexibleLayoutWithoutSquareOverrideOrRowLimit()
    {
        var pattern = Field(ui,"patternCustomization");
        var roots = new[] { (RectTransform)Field(ui,"presetContent"), (RectTransform)Field(ui,"trailContent"), (RectTransform)Field(ui,"materialContent"), (RectTransform)Field(pattern,"patternContent") };
        foreach (var root in roots)
        {
            Assert.That(root.GetComponent(T("CraftCatalogGridLayout")), Is.Null);
            var grid = root.GetComponent<GridLayoutGroup>();
            Assert.That(grid.constraint, Is.EqualTo(GridLayoutGroup.Constraint.Flexible));
            Assert.That(grid.cellSize, Is.EqualTo(new Vector2(428,428)));
            Assert.That(grid.spacing, Is.EqualTo(Vector2.zero));
            Assert.That(grid.padding.horizontal + grid.padding.vertical, Is.Zero);
            Assert.That(root.GetComponent(T("ScrollContentAutoSize")), Is.Not.Null);
        }
        var scroll = (ScrollRect)Field(ui,"styleScroll");
        Assert.That(scroll.vertical, Is.True);
        Assert.That(scroll.viewport.offsetMax.y, Is.EqualTo(0).Within(.01f));
        Assert.That(scroll.viewport.offsetMin.y, Is.EqualTo(0).Within(.01f));
        Assert.That(scroll.transform.Find("Selected Customization"), Is.Null);
    }
    [Test] public void CatalogCardsKeepOriginalPrefabsTitlesAndThumbnailGeometry()
    {
        var prefab = (Component)Field(ui,"cardPrefab");
        Assert.That(AssetDatabase.GetAssetPath(prefab), Is.EqualTo("Assets/Prefub/UI/Common/Buttons/Craft.prefab"));
        var content = (RectTransform)Field(ui,"presetContent");
        var cards = content.GetComponentsInChildren(T("CraftUIButton"), true);
        Assert.That(cards.Length, Is.GreaterThan(6));
        foreach (var card in cards)
        {
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(card.gameObject), Is.EqualTo("Assets/Prefub/UI/Common/Buttons/CraftColourPreset.prefab"));
            var label = (Component)Field(card,"shipName");
            Assert.That(label.gameObject.activeSelf && label.transform.parent.gameObject.activeSelf, Is.True);
            Assert.That(((Image)Field(card,"shipSprite")).rectTransform.sizeDelta, Is.EqualTo(new Vector2(300,300)));
            Assert.That(((Image)Field(card,"shipSprite")).rectTransform.anchorMin, Is.EqualTo(new Vector2(.5f,.5f)));
        }
    }
}
