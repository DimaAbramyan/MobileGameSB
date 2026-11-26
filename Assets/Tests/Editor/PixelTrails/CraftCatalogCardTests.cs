using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;

public sealed class CraftCatalogCardTests
{
    private const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, F).Invoke(target, args);
    private static object Field(object target, string name) => target.GetType().GetField(name, F).GetValue(target);
    private static Color ColorOf(object graphic) => (Color)graphic.GetType().GetProperty("color").GetValue(graphic);

    [Test]
    public void AvailabilityBeforeAwakeCannotBecomeTheDefaultIconTintOrDuplicateClickListeners()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/UI/Common/Buttons/Craft.prefab");
        var root = UnityEngine.Object.Instantiate(prefab);
        root.SetActive(false);
        try
        {
            var card = root.GetComponent(T("CraftUIButton"));
            var icon = Field(card, "shipSprite");
            var button = Field(card, "button");
            Color authored = ColorOf(icon);
            Call(card, "SetAvailability", false);
            Assert.That(ColorOf(icon), Is.Not.EqualTo(authored));
            Call(card, "Awake");
            Call(card, "Awake");
            Call(card, "SetAvailability", true);
            Assert.That(ColorOf(icon), Is.EqualTo(authored));
            Call(card, "SetSelected", true);
            Assert.That(ColorOf(icon), Is.EqualTo(authored), "Selection must only change the card background.");
            Call(card, "SetSelected", false);
            Assert.That(ColorOf(icon), Is.EqualTo(authored));
            int clicks = 0;
            Call(card, "SetClickAction", (Action)(() => clicks++));
            ((UnityEvent)button.GetType().GetProperty("onClick").GetValue(button)).Invoke();
            Assert.That(clicks, Is.EqualTo(1));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [TestCase(720f)]
    [TestCase(1080f)]
    [TestCase(1284f)]
    public void SharedSkinGridFitsThreeColumnsWithoutHorizontalOverflow(float width)
    {
        var root = new GameObject("Skin grid", typeof(RectTransform));
        try
        {
            ((RectTransform)root.transform).sizeDelta = new Vector2(width, 900);
            var uiAssembly = T("CraftUIButton").GetField("button", F).FieldType.Assembly;
            var grid = root.AddComponent(uiAssembly.GetType("UnityEngine.UI.GridLayoutGroup", true));
            var layout = root.AddComponent(T("CraftCatalogGridLayout"));
            Call(layout, "Refresh");
            var cell = (Vector2)grid.GetType().GetProperty("cellSize").GetValue(grid);
            Assert.That(grid.GetType().GetProperty("constraintCount").GetValue(grid), Is.EqualTo(3));
            Assert.That(cell.x * 3, Is.EqualTo(width).Within(.001f));
            Assert.That(cell.y, Is.EqualTo(cell.x));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [Test]
    public void TrailCardThumbnailsShareOneTextureAndKeepTheExistingCatalogIds()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/TrailCatalog.asset");
        var styles = (Array)Field(catalog, "styles");
        Texture2D atlas = null;
        string[] ids = { "none", "dense", "expanding", "breakup", "vortex", "electric", "crystal", "digital", "glitch", "ghost" };
        Assert.That(styles.Length, Is.EqualTo(ids.Length));
        for (int i = 0; i < styles.Length; i++)
        {
            var style = styles.GetValue(i);
            Assert.That(Field(style, "id"), Is.EqualTo(ids[i]));
            var icon = (Sprite)Field(style, "icon");
            Assert.That(icon, Is.Not.Null);
            if (atlas == null) atlas = icon.texture;
            Assert.That(icon.texture, Is.SameAs(atlas));
            Assert.That(icon.name, Is.EqualTo(ids[i]));
        }
    }
}
